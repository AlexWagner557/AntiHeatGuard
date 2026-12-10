using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using SysTempControl;
using System.Text.Json;

namespace AntiHeatGuard.WinUI;

/// <summary>Владеет общими сервисами, настройками, треем и окнами приложения.</summary>
public partial class App : Application
{
    internal SensorService Sensors { get; private set; } = null!;
    internal FanService Fans { get; private set; } = null!;
    internal AppSettings Settings { get; private set; } = new();
    internal string? AppliedMode => _appliedMode;

    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };
    private readonly SettingsStore _store = SettingsStore.Default;
    private readonly DiagnosticLog _log = new(Path.Combine(AppContext.BaseDirectory, "AntiHeatGuard.log"));
    private ReadingUpdateCoordinator? _readingUpdates;
    private Strings _strings = Strings.Load(Strings.DefaultCode);
    private TrayController? _tray;
    private PowerService? _power;
    private GroupProfileMonitor? _monitor;
    private DispatcherQueue? _dispatcherQueue;
    private MainWindow? _window;
    private WidgetWindow? _widget;
    private string? _appliedMode;
    private bool _exiting;

    public App()
    {
        InitializeComponent();
        UnhandledException += (_, args) =>
        {
            try
            {
                System.IO.File.AppendAllText(
                    System.IO.Path.Combine(System.AppContext.BaseDirectory, "winui-crash.log"),
                    $"{System.DateTime.Now:u} {args.Exception}\n");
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

        Sensors = new SensorService(Log);
        Fans = new FanService(Log, _strings.T("fan.name"));
        Settings.ApplyTo(Sensors.Readings);
        Settings.ApplyToFans(Fans.Readings);
        EnsureDefaultRules();
        var controllable = Fans.Readings.Where(fan => fan.Controllable).ToArray();
        if (StaticLibrary.EnsureFans(Settings.StaticPresets, controllable))
            SaveSettings();
        NormalizeProfileGroups();
        ApplyFanMode(ManualModeName(), manual: true);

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
        Refresh();
        if (Settings.Mode is "Widget" or "TrayAndWidget")
            ToggleWidget(true);

        Sensors.StartPolling();
        Fans.StartPolling();
    }

    private TrayMenuCommands BuildCommands() => new(
        SelectSensor, SelectFan, SetRuleBoost, SelectFanMode,
        SetShutdownTimer, SetKeepAwake, ShowWindow, ExitApp);

    // Вызывается после применения нового снимка или после изменения настроек.
    private void Refresh()
    {
        _tray?.Update(Sensors.Readings, Fans.Readings, Settings, _appliedMode ?? ManualModeName());
        _widget?.Update(Sensors.Readings, Fans.Readings);
    }

    private void ToggleWidget(bool show)
    {
        if (show)
        {
            if (_widget is null)
            {
                _widget = new WidgetWindow();
                _widget.PositionChanged += SaveSettings;
                _widget.ApplySettings(Settings);
                _widget.CloseRequested += () => ToggleWidget(false);
                _widget.Closed += (_, _) => _widget = null;
            }
            _widget.ShowWidget();
            _widget.Update(Sensors.Readings, Fans.Readings);
        }
        else
        {
            _widget?.HideWidget();
        }
        Refresh();
    }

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
        Fans.Configure(Settings.FanRules, TemperatureOf);
        Refresh();
    }

    internal void SelectFanMode(string name)
    {
        if (ProfileLibrary.Find(Settings.Profiles, name) is null
            && StaticLibrary.Find(Settings.StaticPresets, name) is null) return;
        if (ManualModeName() == name) return;
        if (_monitor?.CurrentMatch is null)
            ApplyFanMode(name, manual: true);
        else
        {
            RememberManualMode(name);
            SaveSettings();
            Log($"Режим «{name}» запомнен, сейчас действует авторежим по группе программ");
        }
        _window?.RefreshFanModes();
        Refresh();
    }

    private string ManualModeName() =>
        Settings.ActiveStaticPreset is { Length: > 0 } name ? name : Settings.ActiveProfile;

    internal void UpdateProfiles(IReadOnlyList<CoolingProfile> profiles)
    {
        Settings.Profiles.Clear();
        Settings.Profiles.AddRange(profiles);
        NormalizeProfileGroups();
        _monitor?.Configure(Settings.ProfileGroups);

        if (_monitor?.CurrentMatch is null)
        {
            var manual = ManualModeName();
            if (IsStaticMode(manual)) SaveSettings();
            else
            {
                var profile = ProfileLibrary.Find(Settings.Profiles, manual)
                    ?? Settings.Profiles.FirstOrDefault();
                if (profile is not null) ApplyFanMode(profile.Name, manual: true);
            }
        }
        else ApplyDesiredMode(force: true);

        RebuildTray();
        _window?.RefreshFanModes();
        Refresh();
    }

    internal void UpdateStaticPresets(IReadOnlyList<StaticPreset> presets)
    {
        Settings.StaticPresets.Clear();
        Settings.StaticPresets.AddRange(presets);
        NormalizeProfileGroups();
        SaveSettings();
        if (_appliedMode is { Length: > 0 } name && IsStaticMode(name))
            ApplyFanMode(name, manual: _monitor?.CurrentMatch is null);
        RebuildTray();
        _window?.RefreshFanModes();
        Refresh();
    }

    internal void UpdateGroups(IReadOnlyList<ProfileGroup> groups)
    {
        Settings.ProfileGroups.Clear();
        Settings.ProfileGroups.AddRange(groups);
        NormalizeProfileGroups();
        SaveSettings();
        _monitor?.Configure(Settings.ProfileGroups);
        Refresh();
    }

    private bool IsStaticMode(string name) =>
        StaticLibrary.Find(Settings.StaticPresets, name) is not null
        && ProfileLibrary.Find(Settings.Profiles, name) is null;

    private void RememberManualMode(string name)
    {
        if (IsStaticMode(name)) Settings.ActiveStaticPreset = name;
        else
        {
            Settings.ActiveProfile = name;
            Settings.ActiveStaticPreset = "";
        }
    }

    private void NormalizeProfileGroups()
    {
        var modes = Settings.Profiles.Select(profile => profile.Name)
            .Concat(Settings.StaticPresets.Select(preset => preset.Name)).ToArray();
        var usedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (var index = 0; index < Settings.ProfileGroups.Count; index++)
        {
            var group = Settings.ProfileGroups[index];
            var name = group.Name?.Trim() ?? "";
            if (name.Length == 0) name = $"Группа {index + 1}";
            if (!usedNames.Add(name))
            {
                var suffix = 2;
                string candidate;
                do candidate = $"{name} ({suffix++})";
                while (!usedNames.Add(candidate));
                name = candidate;
            }
            group.Name = name;
            if (!modes.Contains(group.ProfileName))
                group.ProfileName = modes.FirstOrDefault() ?? "";
            group.Programs = (group.Programs ?? [])
                .Select(program => program.Trim())
                .Where(program => program.Length > 0)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
        }
    }

    private void ApplyDesiredMode(bool force = false)
    {
        var desired = _monitor?.CurrentMatch ?? ManualModeName();
        if (!force && desired == _appliedMode) return;
        ApplyFanMode(desired, manual: false);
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

    private void ApplyFanMode(string name, bool manual)
    {
        var profile = ProfileLibrary.Find(Settings.Profiles, name);
        var preset = profile is null ? StaticLibrary.Find(Settings.StaticPresets, name) : null;
        if (profile is null && preset is null)
        {
            profile = Settings.Profiles.FirstOrDefault();
            if (profile is null) return;
            name = profile.Name;
        }

        _appliedMode = name;
        var controllable = Fans.Readings.Where(fan => fan.Controllable).ToArray();
        if (preset is not null)
        {
            if (manual) Settings.ActiveStaticPreset = name;
            var speeds = StaticLibrary.SpeedsOf(preset, controllable);
            SaveSettings();
            Fans.SetStaticSpeeds(speeds);
            Log($"Режим вентиляторов: {name} (фикс.)");
        }
        else
        {
            if (manual)
            {
                Settings.ActiveProfile = name;
                Settings.ActiveStaticPreset = "";
            }
            ProfileLibrary.Apply(profile!, Settings.FanRules);
            SaveSettings();
            Fans.SetStaticSpeeds(null);
            Fans.Configure(Settings.FanRules, TemperatureOf);
            Log($"Режим вентиляторов: {name}");
        }
    }

    private void EnsureDefaultRules()
    {
        var controllable = Fans.Readings.Where(fan => fan.Controllable).ToArray();
        var changed = false;
        var number = 0;
        foreach (var fan in controllable)
        {
            number++;
            if (Settings.FanRules.Any(rule => rule.FanId == fan.Id)) continue;
            var gpu = number > 1;
            var sensor = gpu
                ? Sensors.Readings.FirstOrDefault(reading => reading.Group == SensorGroup.GpuDiscrete
                    && reading.LegacyId != "gpu-mem")
                : Sensors.Readings.FirstOrDefault(reading => reading.Group == SensorGroup.Cpu);
            if (sensor is null) continue;
            Settings.FanRules.Add(new FanRule
            {
                FanId = fan.Id,
                SensorId = sensor.Id,
                EnterTemp = 75,
                FullSpeedTemp = gpu ? 105 : 100,
                Enabled = false
            });
            changed = true;
        }
        if (changed) SaveSettings();
    }

    private float? TemperatureOf(string sensorId)
    {
        foreach (var reading in Sensors.Readings)
            if (reading.Id == sensorId || reading.LegacyId == sensorId)
                return reading.Temperature;
        return null;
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
        ToggleWidget(mode != "Tray");
    }

    internal void SetWidgetStyle(string style)
    {
        Settings.WidgetStyle = style;
        SaveSettings();
        _widget?.ApplySettings(Settings);
    }

    internal void SetTopMost(bool enabled)
    {
        Settings.WidgetTopMost = enabled;
        SaveSettings();
        _widget?.ApplySettings(Settings);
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
        _tray?.Dispose();
        _tray = new TrayController(BuildCommands(), _strings);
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
        var language = Settings.Language;
        Settings = new AppSettings { Language = language };
        SettingsNormalization.Apply(Settings);
        ApplyLoadedSettings();
        foreach (var rule in Settings.FanRules) rule.Enabled = true;
        Fans.Configure(Settings.FanRules, TemperatureOf);
        SaveSettings();
        Refresh();
    }

    private void ApplyLoadedSettings()
    {
        _log.SetEnabled(Settings.LoggingEnabled);
        Settings.ApplyTo(Sensors.Readings);
        Settings.ApplyToFans(Fans.Readings);
        EnsureDefaultRules();
        StaticLibrary.EnsureFans(Settings.StaticPresets,
            Fans.Readings.Where(fan => fan.Controllable).ToArray());
        NormalizeProfileGroups();
        ApplyFanMode(ManualModeName(), manual: true);
        _monitor?.Configure(Settings.ProfileGroups);
        _power?.Configure(Settings.Power);
        _strings = Strings.Load(Settings.Language, Log);
        _tray?.Dispose();
        _tray = new TrayController(BuildCommands(), _strings);
        ToggleWidget(Settings.Mode != "Tray");
        _widget?.ApplySettings(Settings);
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

    private void ExitApp()
    {
        if (_exiting) return;
        _exiting = true;
        _readingUpdates?.Dispose();
        _monitor?.Dispose();
        _power?.Dispose();
        _widget?.CloseForExit();
        _tray?.Dispose();
        _window?.Close();
        Sensors.StopAsync().Wait(TimeSpan.FromSeconds(2));
        Fans.StopAsync().Wait(TimeSpan.FromSeconds(2));
        _store.FlushAsync().Wait(TimeSpan.FromSeconds(2));
        _log.StopAsync().Wait(TimeSpan.FromSeconds(2));
        Exit();
    }

    private void SaveSettings() => _store.QueueSave(Settings);

    private void Log(string message)
    {
        System.Diagnostics.Debug.WriteLine(message);
        _log.Write(message);
    }
}
