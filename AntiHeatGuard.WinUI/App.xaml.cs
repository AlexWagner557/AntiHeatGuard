using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using SysTempControl;
using System.Text.Json;

namespace AntiHeatGuard.WinUI;

/// <summary>Composition root: создаёт сервисы и связывает их с окнами приложения.</summary>
public partial class App : Application
{
    internal SensorService Sensors { get; private set; } = null!;
    internal FanService Fans { get; private set; } = null!;
    internal AppSettings Settings { get; private set; } = new();
    internal string? AppliedMode => _cooling?.AppliedMode;

    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };
    private readonly SettingsStore _store = SettingsStore.Default;
    private readonly DiagnosticLog _log = new(Path.Combine(AppContext.BaseDirectory, "AntiHeatGuard.log"));
    private Strings _strings = Strings.Load(Strings.DefaultCode);
    private ReadingUpdateCoordinator? _readingUpdates;
    private CoolingModeCoordinator? _cooling;
    private WidgetLifecycleController? _widgets;
    private TrayController? _tray;
    private PowerService? _power;
    private GroupProfileMonitor? _monitor;
    private DispatcherQueue? _dispatcherQueue;
    private MainWindow? _window;
    private AppShutdownCoordinator? _shutdown;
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
        Settings = await _store.LoadAsync();
        SettingsNormalization.Apply(Settings);
        _log.SetEnabled(Settings.LoggingEnabled);
        _strings = Strings.Load(Settings.Language, Log);
        Strings.EnsureDefaultFiles(Log);

        Sensors = await SensorService.CreateAsync(Log);
        Fans = await FanService.CreateAsync(Log, _strings.T("fan.name"));
        Settings.ApplyTo(Sensors.Readings);
        Settings.ApplyToFans(Fans.Readings);
        _cooling = new CoolingModeCoordinator(Settings, Sensors.Readings, Fans, SaveSettings, Log);
        _cooling.Initialize();

        _monitor = new GroupProfileMonitor(Log);
        _monitor.MatchChanged += OnGroupMatchChanged;
        _monitor.Configure(Settings.ProfileGroups);
        _monitor.StartPolling(5000);

        _power = new PowerService(Log, () => Sensors.Readings);
        _power.Expired += OnPowerExpired;
        _power.Configure(Settings.Power);
        _power.Start();

        _tray = new TrayController(BuildCommands(), _strings);
        _readingUpdates = new ReadingUpdateCoordinator(Sensors, Fans,
            action => _dispatcherQueue?.TryEnqueue(() => action()));
        _readingUpdates.ReadingsApplied += Refresh;
        _readingUpdates.Start();
        _widgets = new WidgetLifecycleController(() => Settings, Sensors.Readings, Fans.Readings, SaveSettings);
        Refresh();
        _widgets.SetMode(Settings.Mode);

        Sensors.StartPolling();
        Fans.StartPolling();
    }

    private TrayMenuCommands BuildCommands() => new(
        SelectSensor, SelectFan, SetRuleBoost, SelectFanMode,
        SetShutdownTimer, SetKeepAwake, ShowWindow, ExitApp);

    private void Refresh() =>
        _tray?.Update(Sensors.Readings, Fans.Readings, Settings, AppliedMode ?? _cooling!.ManualModeName());

    private void ShowWindow()
    {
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

    internal void SetRuleBoost(FanRule rule, bool enabled)
    {
        rule.Enabled = enabled;
        SaveSettings();
        _cooling?.ConfigureRules();
        Refresh();
    }

    internal void SelectFanMode(string name)
    {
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

    internal void UpdateStaticPresets(IReadOnlyList<StaticPreset> presets)
    {
        _cooling?.UpdateStaticPresets(presets, _monitor?.CurrentMatch);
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
        _tray = new TrayController(BuildCommands(), _strings);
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

    internal void SetTransparency(bool enabled)
    {
        Settings.UiTransparency = enabled;
        SaveSettings();
        _window?.ApplyAppearance(Settings);
    }

    internal void SetAccentTint(string hex)
    {
        Settings.UiAccent = hex;
        SaveSettings();
        _window?.ApplyAppearance(Settings);
    }

    internal void SetLogging(bool enabled)
    {
        Settings.LoggingEnabled = enabled;
        _log.SetEnabled(enabled);
        SaveSettings();
        if (enabled) Log("Логирование включено");
    }

    internal void ChangeLanguage(string code)
    {
        Settings.Language = code;
        _strings = Strings.Load(code, Log);
        SaveSettings();
        RebuildTray();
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

    internal Task ExportSettings(string path) =>
        File.WriteAllTextAsync(path, JsonSerializer.Serialize(Settings, JsonOptions));

    internal async Task ImportSettings(string path)
    {
        var imported = JsonSerializer.Deserialize<AppSettings>(await File.ReadAllTextAsync(path))
            ?? throw new InvalidDataException("Файл настроек пуст");
        SettingsNormalization.Apply(imported);
        Settings.CopyFrom(imported);
        ApplyLoadedSettings();
    }

    internal void ResetSettings()
    {
        var defaults = new AppSettings { Language = Settings.Language };
        SettingsNormalization.Apply(defaults);
        Settings.CopyFrom(defaults);
        ApplyLoadedSettings();
        foreach (var rule in Settings.FanRules) rule.Enabled = true;
        _cooling?.ConfigureRules();
        SaveSettings();
        Refresh();
    }

    private void ApplyLoadedSettings()
    {
        _log.SetEnabled(Settings.LoggingEnabled);
        Settings.ApplyTo(Sensors.Readings);
        Settings.ApplyToFans(Fans.Readings);
        _cooling?.Initialize();
        _monitor?.Configure(Settings.ProfileGroups);
        _power?.Configure(Settings.Power);
        _strings = Strings.Load(Settings.Language, Log);
        RebuildTray();
        _widgets?.ApplySettings();
        _widgets?.SetMode(Settings.Mode);
        _window?.ApplyAppearance(Settings);
        SaveSettings();
        Refresh();
    }

    private void OnPowerExpired()
    {
        if (_exiting) return;
        SaveSettings();
        Refresh();
    }

    private async void ExitApp()
    {
        if (_exiting) return;
        _shutdown ??= new AppShutdownCoordinator(PrepareForExit,
        [
            ("датчики", () => Sensors.StopAsync()),
            ("вентиляторы", () => Fans.StopAsync()),
            ("группы программ", () => _monitor?.StopAsync() ?? Task.CompletedTask),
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
    }

    private void SaveSettings() => _store.QueueSave(Settings);

    private void Log(string message)
    {
        System.Diagnostics.Debug.WriteLine(message);
        _log.Write(message);
    }
}
