using System.Runtime.InteropServices;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using SysTempControl;

namespace AntiHeatGuard.WinUI;

/// <summary>Composition root: создаёт сервисы и связывает их с окнами приложения.</summary>
public partial class App : Application
{
    internal HardwareSession Hardware { get; private set; } = null!;
    internal string? ReadError => _store.ReadError;
    internal string? HardwareError { get; private set; }
    internal AppSettings Settings { get; private set; } = null!;
    internal string? AppliedMode => Cooling?.AppliedMode;

    private Mutex? _instance;
    private readonly SettingsStore _store = SettingsStore.Default;
    private readonly DiagnosticLog _log = new(Path.Combine(AppContext.BaseDirectory, "AntiHeatGuard.log"));
    private readonly CancellationTokenSource _stopping = new();
    private Task _initialization = Task.CompletedTask;
    private Strings _strings = null!;
    private UiStallMonitor? _uiDiagnostics;
    private ReadingUpdateCoordinator? _readingUpdates;
    private ICoolingModeCoordinator? Cooling => Hardware.Cooling;
    internal WidgetPlacement WidgetPlacement { get; private set; } = null!;
    private WidgetLifecycleController? _widgets;
    internal ResourceWidgetController ResourceWidget { get; private set; } = null!;
    private TrayController? _tray;
    private IGroupProfileMonitor? _monitor;
    internal SettingsCoordinator Configuration { get; private set; } = null!;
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
        _instance = SingleInstance.TryAcquire();
        if (_instance is null)
        {
            Exit();
            return;
        }

        _dispatcherQueue = DispatcherQueue.GetForCurrentThread();
        (Settings, _strings) = await SettingsCoordinator.LoadAsync(_store, _log);
        Loc.SetStrings(_strings);
        Configuration = new SettingsCoordinator(Settings, _store, Log);
        Hardware = new HardwareSession(Settings, _store, _log);
        Hardware.Power.Expired += OnPowerExpired;
        Hardware.Power.Failed += OnPowerFailed;
        _uiDiagnostics = new UiStallMonitor(
            action => _dispatcherQueue.TryEnqueue(() => action()), _log);
        _uiDiagnostics.SetEnabled(Settings.LoggingEnabled);

        // Сначала лёгкий каркас с подписями; аппаратные источники подменят его в этом же окне.
        WidgetPlacement = new WidgetPlacement(_dispatcherQueue, Log);
        _widgets = new WidgetLifecycleController(Settings, WidgetPlaceholderSources.Create(), _store,
            _uiDiagnostics);
        _widgets.MoveFinished += () =>
        {
            if (_trayRefreshPending) _dispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, Refresh);
        };
        _widgets.CloseRequested += ToggleTemperature;
        _widgets.SetMode(Settings.Mode);
        ResourceWidget = new ResourceWidgetController(Settings, _store, _uiDiagnostics, _dispatcherQueue, Log);
        ResourceWidget.CloseRequested += ToggleResources;
        ResourceWidget.RowsChanged += LoadTrayResources;
        ResourceWidget.Configure();
        RebuildTray();
        Refresh(); // Градусник и базовое меню не ждут обнаружение оборудования.
        _initialization = InitializeHardwareAsync();
        if (ReadError is null) _ = ApplyStartupSchedulesAsync();
    }

    private async Task ApplyStartupSchedulesAsync()
    {
        if (await Configuration.SynchronizeStartupAsync() is { } error && !_exiting)
            Warn(Loc.T("ui.scheduler") + Environment.NewLine + error);
    }

    internal Task RetryHardwareAsync()
    {
        if (!_exiting && _initialization.IsCompleted && HardwareError is not null)
            _initialization = InitializeHardwareAsync();
        return _initialization;
    }

    private async Task InitializeHardwareAsync()
    {
        try
        {
            await Hardware.OpenAsync(_strings.T("fan.name"), _stopping.Token);
            if (_exiting) return;
            HardwareError = Hardware.Error;
            _readingUpdates?.Dispose();
            _readingUpdates = new ReadingUpdateCoordinator(Hardware.Sensors, Hardware.Fans,
                action => _dispatcherQueue!.TryEnqueue(() => action()), _uiDiagnostics);
            _readingUpdates.ReadingsApplied += Refresh;
            _readingUpdates.Start();
            _readingUpdates.Schedule();
            _widgets?.ReplaceSources(Hardware.Readings, Hardware.FanReadings);
            if (_monitor is null)
            {
                _monitor = new GroupProfileMonitor(_log);
                _monitor.MatchChanged += OnGroupMatchChanged;
                _monitor.Configure(Settings.ProfileGroups);
                _monitor.StartPolling(5000);
            }
            if (_monitor.CurrentMatch is { } match) Cooling?.ApplyDesiredMode(match);
            _hardwareReady = true;
            _window?.ReloadHardware();
            RebuildTray();
            Refresh();
        }
        catch (Exception error)
        {
            HardwareError = error.Message;
            Log($"Ошибка инициализации оборудования: {error}");
        }

        if (!_exiting && (HardwareError is not null || ReadError is not null))
        {
            ShowWindow();
            _window?.ShowIssues();
        }
    }

    private TrayMenuCommands BuildCommands() => new(
        ToggleResources, ToggleTemperature, SelectWidgetItem, Cooling is null ? null : SelectFanMode,
        minutes => { SetShutdownTimer(minutes); _window?.ReloadPower(); },
        mode => { SetKeepAwake(mode); _window?.ReloadPower(); }, ShowWindow, ExitApp);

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
        _tray?.Update(Hardware.Readings, Hardware.FanReadings, Settings,
            AppliedMode ?? Cooling?.ManualModeName() ?? Settings.ActiveProfile);
    }

    private void ShowWindow()
    {
        if (_exiting) return;
        if (_window is null)
        {
            _window = new MainWindow();
            _window.Closed += (_, _) => _window = null;
        }
        _window.Activate();
    }

    internal void SelectWidgetItem(IDisplayRow row, bool enabled)
    {
        switch (row)
        {
            case SensorReading sensor:
                sensor.Enabled = enabled;
                Settings.CaptureFrom(Hardware.Readings);
                break;
            case FanReading fan:
                fan.Enabled = enabled;
                Settings.CaptureFromFans(Hardware.FanReadings);
                break;
            case ResourceReading resource:
                Settings.SetResourceEnabled(resource, enabled);
                ResourceWidget.Configure();
                break;
        }
        SaveSettings();
        if (row is not ResourceReading) Refresh();
    }

    internal void SelectFanMode(string name)
    {
        Cooling?.SelectFanMode(name, _monitor?.CurrentMatch);
        _window?.RefreshFanModes();
        Refresh();
    }

    internal void UpdateProfiles(IReadOnlyList<CoolingProfile> profiles)
    {
        Cooling?.UpdateProfiles(profiles, _monitor?.CurrentMatch);
        _monitor?.Configure(Settings.ProfileGroups);
        RebuildTray();
        _window?.RefreshFanModes();
        Refresh();
    }

    internal void UpdateGroups(IReadOnlyList<ProfileGroup> groups)
    {
        Cooling?.UpdateGroups(groups);
        _monitor?.Configure(Settings.ProfileGroups);
        Refresh();
    }

    private void ApplyDesiredMode(bool force = false)
    {
        Cooling?.ApplyDesiredMode(_monitor?.CurrentMatch, force);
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
        LoadTrayTemperatures();
        LoadTrayResources();
    }

    private void LoadTrayTemperatures()
    {
        IEnumerable<IDisplayRow> rows = _hardwareReady
            ? Hardware.Readings.Cast<IDisplayRow>().Concat(Hardware.FanReadings) : [];
        _tray?.Temperature.SetRows(rows, Settings.TemperatureOrder);
    }

    private void LoadTrayResources() =>
        _tray?.Resources.SetRows(ResourceWidget.Rows, Settings.ResourceOrder, ResourceWidget.DiscoveryFailed);

    private void ToggleTemperature()
    {
        Settings.SetTemperatureWidget(Settings.Mode == "Tray");
        SetDisplayMode(Settings.Mode);
        _window?.ReloadWidgetSettings();
    }

    private void ToggleResources()
    {
        SetResources(!Settings.ResourcesEnabled, Settings.ResourcesStyle);
        _window?.ReloadWidgetSettings();
    }

    internal void SetShutdownTimer(int minutes)
    {
        Settings.Power.SetShutdownTimer(minutes);
        CommitPower();
        Log(minutes > 0 ? $"Таймер выключения: через {minutes} мин" : "Таймер выключения отменён");
        Refresh();
    }

    internal void SetKeepAwake(string mode)
    {
        Settings.Power.SetKeepAwake(mode);
        CommitPower();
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

    private void ApplyWidgetSettings(bool restorePosition = false)
    {
        _widgets?.ApplySettings(restorePosition);
        ResourceWidget.Configure(restorePosition);
    }

    internal void SaveWidgetOrder(bool resources)
    {
        SaveSettings();
        if (resources)
        {
            ResourceWidget.Configure();
            LoadTrayResources();
        }
        else
        {
            _widgets?.ApplySettings();
            LoadTrayTemperatures();
        }
    }

    internal void SetResources(bool enabled, string style)
    {
        Settings.ResourcesEnabled = enabled;
        Settings.ResourcesStyle = style;
        _tray?.Resources.SetEnabled(enabled);
        SaveSettings();
        ResourceWidget.Configure();
    }

    internal void SetWidgetStyle(string style)
    {
        Settings.WidgetStyle = style;
        SaveSettings();
        ApplyWidgetSettings();
    }

    internal void SetTopMost(bool enabled)
    {
        Settings.WidgetTopMost = enabled;
        SaveSettings();
        ApplyWidgetSettings();
    }

    internal void SetWidgetShadow(bool enabled)
    {
        Settings.WidgetShadow = enabled;
        SaveSettings();
        ApplyWidgetSettings();
    }

    internal void SetTransparency(bool enabled)
    {
        Settings.UiTransparency = enabled;
        SaveSettings();
        _window?.ApplyAppearance(Settings);
        ApplyWidgetSettings();
    }

    internal void SetAccentTint(string hex)
    {
        Settings.UiAccent = hex;
        SaveSettings();
        _window?.ApplyAppearance(Settings);
        ApplyWidgetSettings();
    }

    internal void SetAccentOnly(bool enabled)
    {
        Settings.UiAccentOnly = enabled;
        SaveSettings();
        _window?.ApplyAppearance(Settings);
        ApplyWidgetSettings();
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
        ApplyLanguage();
        SaveSettings();
        RebuildTray();
        _window?.OnLanguageChanged();
        Refresh();
    }

    private void ApplyLanguage()
    {
        foreach (var fan in Hardware.FanReadings) fan.Localize(_strings);
        Loc.SetStrings(_strings);
    }

    internal void SetOverheat(bool enabled, float temperature, int seconds)
    {
        Settings.Power.OverheatProtection = enabled;
        Settings.Power.OverheatTemp = (float)Math.Clamp(temperature, 50, 115);
        Settings.Power.OverheatSeconds = Math.Clamp(seconds, 60, 3600);
        CommitPower();
    }

    private void CommitPower()
    {
        Hardware.ConfigurePower();
        SaveSettings();
    }

    internal Task<UpdateRelease> CheckForUpdatesAsync() => _updates.GetLatestAsync();

    internal Task ExportSettings(string path) => SettingsTransfer.ExportAsync(Settings, path);

    internal Task<string?> ImportSettings(string path) => Configuration.ReplaceAsync(path, ApplyLoadedSettings);
    internal Task<string?> ResetSettings() => Configuration.ReplaceAsync(null, ApplyLoadedSettings);
    internal Task<string?> ApplySchedulesAsync() => Configuration.SynchronizeAsync();

    internal Task<string?> UpdateSchedulesAsync(IReadOnlyList<ScheduledProgram> programs)
    {
        Settings.Schedules.TrackPrograms();
        Settings.Schedules.Programs = programs.Select(program => program.Clone()).ToList();
        return ApplySchedulesAsync();
    }

    internal Task<string?> ClearScheduledTasksAsync()
    {
        Settings.CancelScheduledActions();
        Hardware.ConfigurePower();
        _window?.ReloadPower();
        Refresh();
        return Configuration.SynchronizeAsync(clear: true);
    }

    private void ApplyLoadedSettings()
    {
        _log.SetEnabled(Settings.LoggingEnabled);
        _uiDiagnostics?.SetEnabled(Settings.LoggingEnabled);
        Settings.ApplyTo(Hardware.Readings);
        Settings.ApplyToFans(Hardware.FanReadings);
        Hardware.InitializeCooling();
        _monitor?.Configure(Settings.ProfileGroups);
        // При импорте та же группа может остаться активной без события MatchChanged.
        if (_monitor?.CurrentMatch is { } match && Settings.ProfileGroups.Any(g => g.ProfileName == match))
            Cooling?.ApplyDesiredMode(match);
        Hardware.ConfigurePower(restore: true);
        _strings = Strings.Load(Settings.Language, Log);
        ApplyLanguage();
        RebuildTray();
        _window?.OnLanguageChanged();
        ApplyWidgetSettings(restorePosition: true);
        _widgets?.SetMode(Settings.Mode);
        _window?.ApplyAppearance(Settings);
        Refresh();
    }

    private void OnPowerExpired()
    {
        if (_exiting) return;
        _dispatcherQueue?.TryEnqueue(() =>
        {
            if (_exiting || !Hardware.ApplyExpirations()) return;
            SaveSettings();
            _window?.ReloadPower();
            Refresh();
        });
    }

    private void OnPowerFailed(string details) => _dispatcherQueue?.TryEnqueue(() =>
    {
        if (_exiting) return;
        _window?.ReloadPower();
        Warn(Loc.T("power.failed", details));
    });

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int MessageBox(IntPtr hwnd, string text, string caption, uint type);

    private static void Warn(string message) => MessageBox(IntPtr.Zero, message, "Anti Heat Guard", 0x30);

    private async Task StopHardwareAsync()
    {
        await _initialization;
        await Hardware.StopAsync();
    }

    private async void ExitApp()
    {
        if (_exiting) return;
        _shutdown ??= new AppShutdownCoordinator(PrepareForExit,
        [
            ("оборудование", StopHardwareAsync),
            ("ресурсы", () => ResourceWidget.Stopped),
            ("группы программ", () => _monitor?.StopAsync() ?? Task.CompletedTask),
            ("планировщик", Configuration.WaitForIdleAsync),
            ("настройки", () => ReadError is null ? _store.FlushAsync() : Task.CompletedTask),
            ("журнал", () => _log.StopAsync())
        ], TimeSpan.FromSeconds(5), Log);

        try
        {
            await _shutdown.RunAsync();
            if (_shutdown.Failures.Count > 0)
                Warn(Loc.T("exit.failed", string.Join(Environment.NewLine, _shutdown.Failures)));
        }
        finally
        {
            _stopping.Dispose();
            Exit();
            _instance?.Dispose();
        }
    }

    private void PrepareForExit()
    {
        _exiting = true;
        _stopping.Cancel();
        Hardware.Detach();
        Configuration.StopAcceptingChanges();
        _readingUpdates?.Dispose();
        if (_monitor is not null) _monitor.MatchChanged -= OnGroupMatchChanged;
        ResourceWidget.RowsChanged -= LoadTrayResources;
        ResourceWidget.Stop();
        _widgets?.CloseForExit();
        WidgetPlacement.Dispose();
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
