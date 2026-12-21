using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using SysTempControl;

namespace AntiHeatGuard.WinUI;

/// <summary>Composition root: создаёт сервисы и связывает их с окнами приложения.</summary>
public partial class App : Application
{
    internal ISensorService Sensors { get; private set; } = null!;
    internal IFanService Fans { get; private set; } = null!;
    internal AppSettings Settings { get; private set; } = null!;
    internal string? AppliedMode => _cooling?.AppliedMode;

    private ServiceProvider _services = null!;
    private ISettingsStore _store = null!;
    private IDiagnosticLog _log = null!;
    private Strings _strings = null!;
    private UiStallMonitor? _uiDiagnostics;
    private ReadingUpdateCoordinator? _readingUpdates;
    private ICoolingModeCoordinator? _cooling;
    private WidgetLifecycleController? _widgets;
    private TrayController? _tray;
    private IPowerService? _power;
    private IGroupProfileMonitor? _monitor;
    private IScheduleService _schedules = null!;
    private readonly IUpdateService _updates = new UpdateService();
    private DispatcherQueue? _dispatcherQueue;
    private MainWindow? _window;
    private AppShutdownCoordinator? _shutdown;
    private bool _hardwareReady;
    private bool _trayRefreshPending;
    private bool _exiting;

    public App()
    {
        InitializeComponent();
        UnhandledException += (_, args) =>
        {
            try
            {
                File.AppendAllText(Path.Combine(AppContext.BaseDirectory, "winui-crash.log"),
                    $"{DateTime.Now:u} {args.Exception}\n");
            }
            catch { /* журнал не должен ронять приложение */ }
            args.Handled = true;
        };
    }

    protected override async void OnLaunched(LaunchActivatedEventArgs args)
    {
        _dispatcherQueue = DispatcherQueue.GetForCurrentThread();
        var bootstrap = await AppComposition.LoadAsync();
        Settings = bootstrap.Settings;
        _store = bootstrap.Store;
        _log = bootstrap.Log;
        _strings = bootstrap.Strings;
        Loc.SetStrings(_strings);
        _schedules = new ScheduleService(Log);
        _uiDiagnostics = new UiStallMonitor(
            action => _dispatcherQueue.TryEnqueue(() => action()), _log);
        _uiDiagnostics.SetEnabled(Settings.LoggingEnabled);

        // Сначала лёгкий каркас с подписями; аппаратные источники подменят его в этом же окне.
        _widgets = new WidgetLifecycleController(Settings, WidgetPlaceholderSources.Create(), _store,
            _uiDiagnostics);
        _widgets.MoveFinished += () =>
        {
            if (_trayRefreshPending) _dispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, Refresh);
        };
        _widgets.SetMode(Settings.Mode);
        _tray = new TrayController(BuildCommands(), _strings, _uiDiagnostics);
        Refresh(); // Градусник и базовое меню не ждут обнаружение оборудования.
        _ = ApplySchedulesSafelyAsync();
        _ = InitializeHardwareAsync(bootstrap);
    }

    private async Task InitializeHardwareAsync(AppBootstrap bootstrap)
    {
        try
        {
            _services = await AppComposition.CreateAsync(bootstrap, _dispatcherQueue!, _uiDiagnostics!);
            if (_exiting)
            {
                await Task.WhenAll(
                    _services.GetRequiredService<ISensorService>().StopAsync(),
                    _services.GetRequiredService<IFanService>().StopAsync());
                return;
            }
            Sensors = Get<ISensorService>();
            Fans = Get<IFanService>();
            _widgets?.ReplaceSources(Sensors.Readings, Fans.Readings);

            _cooling = Get<ICoolingModeCoordinator>();
            using (_uiDiagnostics!.Measure("Cooling.Initialize")) _cooling.Initialize();

            _monitor = Get<IGroupProfileMonitor>();
            _monitor.MatchChanged += OnGroupMatchChanged;
            _monitor.Configure(Settings.ProfileGroups);
            _monitor.StartPolling(5000);

            _power = Get<IPowerService>();
            _power.Expired += OnPowerExpired;
            _power.Configure(Settings.Power);
            _power.Start();

            _hardwareReady = true;
            RebuildTray();
            _readingUpdates = Get<ReadingUpdateCoordinator>();
            _readingUpdates.ReadingsApplied += Refresh;
            _readingUpdates.Start();
            Refresh();

            Sensors.StartPolling();
            Fans.StartPolling();
        }
        catch (Exception error)
        {
            Log($"Ошибка инициализации оборудования: {error}");
        }
    }

    private T Get<T>() where T : notnull => _services.GetRequiredService<T>();

    private TrayMenuCommands BuildCommands() => new(
        SelectSensor, SelectFan, SelectFanMode,
        SetShutdownTimer, SetKeepAwake, ShowWindow, ExitApp);

    private void Refresh()
    {
        if (_exiting) return;
        // Датчики продолжают обновляться. Оболочке достаточно последнего состояния трея.
        if (_widgets?.IsMoving == true)
        {
            _trayRefreshPending = true;
            return;
        }
        _trayRefreshPending = false;
        using var scope = _uiDiagnostics?.Measure("App.Refresh");
        if (!_hardwareReady)
        {
            _tray?.Update(Array.Empty<SensorReading>(), Array.Empty<FanReading>(),
                Settings, Settings.ActiveProfile);
            return;
        }
        _tray?.Update(Sensors.Readings, Fans.Readings, Settings,
            AppliedMode ?? _cooling?.ManualModeName() ?? Settings.ActiveProfile);
    }

    private void ShowWindow()
    {
        if (!_hardwareReady || _exiting) return;
        if (_window is null)
        {
            _window = new MainWindow();
            _window.Closed += (_, _) => _window = null;
        }
        _window.Activate();
    }

    internal void SelectSensor(SensorReading reading, bool enabled)
    {
        reading.Enabled = enabled;
        Settings.CaptureFrom(Sensors.Readings);
        SaveSettings();
        Refresh();
    }

    internal void SelectFan(FanReading fan, bool enabled)
    {
        fan.Enabled = enabled;
        Settings.CaptureFromFans(Fans.Readings);
        SaveSettings();
        Refresh();
    }

    internal void SelectFanMode(string name)
    {
        if (!_hardwareReady)
        {
            if (ProfileLibrary.Find(Settings.Profiles, name) is null) return;
            Settings.ActiveProfile = name;
            SaveSettings();
            Refresh();
            return;
        }
        _cooling?.SelectFanMode(name, _monitor?.CurrentMatch);
        _window?.RefreshFanModes();
        Refresh();
    }

    internal void UpdateProfiles(IReadOnlyList<CoolingProfile> profiles)
    {
        _cooling?.UpdateProfiles(profiles, _monitor?.CurrentMatch);
        _monitor?.Configure(Settings.ProfileGroups);
        RebuildTray();
        _window?.RefreshFanModes();
        Refresh();
    }

    internal void UpdateGroups(IReadOnlyList<ProfileGroup> groups)
    {
        _cooling?.UpdateGroups(groups);
        _monitor?.Configure(Settings.ProfileGroups);
        Refresh();
    }

    private void ApplyDesiredMode(bool force = false)
    {
        _cooling?.ApplyDesiredMode(_monitor?.CurrentMatch, force);
        RebuildTray();
        _window?.RefreshFanModes();
        Refresh();
    }

    private void OnGroupMatchChanged()
    {
        if (_exiting) return;
        _dispatcherQueue?.TryEnqueue(() =>
        {
            if (!_exiting) ApplyDesiredMode();
        });
    }

    private void RebuildTray()
    {
        _tray?.Dispose();
        _tray = new TrayController(BuildCommands(), _strings, _uiDiagnostics!);
    }

    internal void SetShutdownTimer(int minutes)
    {
        Settings.Power.ShutdownAt = minutes > 0 ? DateTime.Now.AddMinutes(minutes) : null;
        SaveSettings();
        _power?.Configure(Settings.Power);
        Log(minutes > 0 ? $"Таймер выключения: через {minutes} мин" : "Таймер выключения отменён");
        Refresh();
    }

    internal void SetKeepAwake(string mode)
    {
        Settings.Power.KeepAwake = mode;
        Settings.Power.KeepAwakeUntil = mode.StartsWith('M')
            && int.TryParse(mode[1..], out var minutes)
                ? DateTime.Now.AddMinutes(minutes)
                : null;
        SaveSettings();
        _power?.Configure(Settings.Power);
        Log($"Бодрствование: {mode}");
        Refresh();
    }

    internal void SetDisplayMode(string mode)
    {
        if (mode is not ("Tray" or "Widget" or "TrayAndWidget")) return;
        Settings.Mode = mode;
        SaveSettings();
        _widgets?.SetMode(mode);
        Refresh();
    }

    internal void SetWidgetStyle(string style)
    {
        Settings.WidgetStyle = style;
        SaveSettings();
        _widgets?.ApplySettings();
    }

    internal void SetTopMost(bool enabled)
    {
        Settings.WidgetTopMost = enabled;
        SaveSettings();
        _widgets?.ApplySettings();
    }

    internal void SetWidgetShadow(bool enabled)
    {
        Settings.WidgetShadow = enabled;
        SaveSettings();
        _widgets?.ApplySettings();
    }

    internal void SetTransparency(bool enabled)
    {
        Settings.UiTransparency = enabled;
        SaveSettings();
        _window?.ApplyAppearance(Settings);
        _widgets?.ApplySettings();
    }

    internal void SetAccentTint(string hex)
    {
        Settings.UiAccent = hex;
        SaveSettings();
        _window?.ApplyAppearance(Settings);
        _widgets?.ApplySettings();
    }

    internal void SetAccentOnly(bool enabled)
    {
        Settings.UiAccentOnly = enabled;
        SaveSettings();
        _window?.ApplyAppearance(Settings);
        _widgets?.ApplySettings();
    }

    internal void SetLogging(bool enabled)
    {
        Settings.LoggingEnabled = enabled;
        _log.SetEnabled(enabled);
        _uiDiagnostics?.SetEnabled(enabled);
        SaveSettings();
        if (enabled) Log("Логирование включено");
    }

    internal void ChangeLanguage(string code)
    {
        Settings.Language = code;
        _strings = Strings.Load(code, Log);
        Loc.SetStrings(_strings);
        SaveSettings();
        RebuildTray();
        _window?.OnLanguageChanged();
        Refresh();
    }

    internal void SetOverheat(bool enabled, float temperature, int seconds)
    {
        Settings.Power.OverheatProtection = enabled;
        Settings.Power.OverheatTemp = (float)Math.Clamp(temperature, 50, 115);
        Settings.Power.OverheatSeconds = Math.Clamp(seconds, 60, 3600);
        SaveSettings();
        _power?.Configure(Settings.Power);
    }

    internal Task<UpdateRelease> CheckForUpdatesAsync() => _updates.GetLatestAsync();

    internal Task ExportSettings(string path) => SettingsTransfer.ExportAsync(Settings, path);

    internal async Task ImportSettings(string path)
    {
        var previousTasks = Settings.Schedules.ManagedProgramTasks.ToArray();
        var imported = await SettingsTransfer.ImportAsync(path);
        Settings.CopyFrom(imported);
        MergeManagedTasks(previousTasks);
        ApplyLoadedSettings();
        await ApplySchedulesSafelyAsync();
    }

    internal async Task ResetSettings()
    {
        var previousTasks = Settings.Schedules.ManagedProgramTasks.ToArray();
        var defaults = new AppSettings { Language = Settings.Language };
        SettingsNormalization.Apply(defaults);
        Settings.CopyFrom(defaults);
        MergeManagedTasks(previousTasks);
        ApplyLoadedSettings();
        await ApplySchedulesSafelyAsync();
        Refresh();
    }

    private void MergeManagedTasks(IEnumerable<string> previousTasks)
    {
        Settings.Schedules.ManagedProgramTasks = previousTasks
            .Concat(Settings.Schedules.ManagedProgramTasks)
            .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }

    internal Task<string?> ApplySchedulesAsync() => ApplySchedulesSafelyAsync();

    internal async Task<string?> UpdateSchedulesAsync(IReadOnlyList<ScheduledProgram> programs)
    {
        Settings.Schedules.Programs = programs.Select(program => program.Clone()).ToList();
        return await ApplySchedulesSafelyAsync();
    }

    internal async Task<string?> ClearScheduledTasksAsync()
    {
        try
        {
            var error = await _schedules.DeleteAllAsync(Settings.Schedules);
            SaveSettings();
            if (error is not null) Log($"Очистка заданий AHG: {error}");
            Refresh();
            return error;
        }
        catch (Exception error)
        {
            Log($"Очистка заданий AHG: {error}");
            return error.Message;
        }
    }

    private async Task<string?> ApplySchedulesSafelyAsync()
    {
        try
        {
            var error = await _schedules.ApplyAsync(Settings.Schedules);
            SaveSettings();
            if (error is not null) Log($"Синхронизация расписаний: {error}");
            return error;
        }
        catch (Exception error)
        {
            Log($"Синхронизация расписаний: {error}");
            return error.Message;
        }
    }

    private void ApplyLoadedSettings()
    {
        _log.SetEnabled(Settings.LoggingEnabled);
        _uiDiagnostics?.SetEnabled(Settings.LoggingEnabled);
        Settings.ApplyTo(Sensors.Readings);
        Settings.ApplyToFans(Fans.Readings);
        _cooling?.Initialize();
        _monitor?.Configure(Settings.ProfileGroups);
        // При импорте та же группа может остаться активной без события MatchChanged.
        if (_monitor?.CurrentMatch is { } match && Settings.ProfileGroups.Any(g => g.ProfileName == match))
            _cooling?.ApplyDesiredMode(match);
        _power?.Configure(Settings.Power);
        _strings = Strings.Load(Settings.Language, Log);
        Loc.SetStrings(_strings);
        RebuildTray();
        _window?.OnLanguageChanged();
        _widgets?.ApplySettings();
        _widgets?.SetMode(Settings.Mode);
        _window?.ApplyAppearance(Settings);
        SaveSettings();
        Refresh();
    }

    private void OnPowerExpired()
    {
        if (_exiting) return;
        _dispatcherQueue?.TryEnqueue(() =>
        {
            if (_exiting) return;
            SaveSettings();
            Refresh();
        });
    }

    private async void ExitApp()
    {
        if (_exiting) return;
        _shutdown ??= new AppShutdownCoordinator(PrepareForExit,
        [
            ("датчики", () => Sensors?.StopAsync() ?? Task.CompletedTask),
            ("вентиляторы", () => Fans?.StopAsync() ?? Task.CompletedTask),
            ("группы программ", () => _monitor?.StopAsync() ?? Task.CompletedTask),
            ("планировщик", () => ScheduledTaskRunner.WaitForIdleAsync()),
            ("настройки", () => _store.FlushAsync()),
            ("журнал", () => _log.StopAsync())
        ], TimeSpan.FromSeconds(2), Log);

        try { await _shutdown.RunAsync(); }
        finally { Exit(); }
    }

    private void PrepareForExit()
    {
        _exiting = true;
        _readingUpdates?.Dispose();
        if (_monitor is not null) _monitor.MatchChanged -= OnGroupMatchChanged;
        if (_power is not null)
        {
            _power.Expired -= OnPowerExpired;
            _power.Dispose();
        }
        _widgets?.CloseForExit();
        _tray?.Dispose();
        _window?.Close();
        _uiDiagnostics?.Dispose();
    }

    private void SaveSettings() => _store.QueueSave(Settings);

    private void Log(string message)
    {
        System.Diagnostics.Debug.WriteLine(message);
        _log.Write(message);
    }
}
