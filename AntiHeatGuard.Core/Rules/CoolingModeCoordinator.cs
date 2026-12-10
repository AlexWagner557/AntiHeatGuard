namespace SysTempControl;

internal interface ICoolingModeCoordinator
{
    string? AppliedMode { get; }
    void Initialize();
    string ManualModeName();
    void ConfigureRules();
    void SelectFanMode(string name, string? groupMatch);
    void UpdateProfiles(IReadOnlyList<CoolingProfile> profiles, string? groupMatch);
    void UpdateStaticPresets(IReadOnlyList<StaticPreset> presets, string? groupMatch);
    void UpdateGroups(IReadOnlyList<ProfileGroup> groups);
    void ApplyDesiredMode(string? groupMatch, bool force = false);
}

/// <summary>Доменный сервис режимов охлаждения, не знающий об окнах и трее.</summary>
internal sealed class CoolingModeCoordinator : ICoolingModeCoordinator
{
    private readonly AppSettings _settings;
    private readonly IReadOnlyList<SensorReading> _sensors;
    private readonly IFanControlService _fans;
    private readonly ISettingsStore _store;
    private readonly IDiagnosticLog _log;

    public CoolingModeCoordinator(AppSettings settings, IReadOnlyList<SensorReading> sensors,
        IFanControlService fans, ISettingsStore store, IDiagnosticLog log)
    {
        _settings = settings;
        _sensors = sensors;
        _fans = fans;
        _store = store;
        _log = log;
    }

    public string? AppliedMode { get; private set; }

    public void Initialize()
    {
        EnsureDefaultRules();
        if (StaticLibrary.EnsureFans(_settings.StaticPresets, ControllableFans())) _store.QueueSave(_settings);
        NormalizeProfileGroups();
        ApplyFanMode(ManualModeName(), manual: true);
    }

    public string ManualModeName() =>
        _settings.ActiveStaticPreset is { Length: > 0 } name ? name : _settings.ActiveProfile;

    public void ConfigureRules() => _fans.Configure(_settings.FanRules, TemperatureOf);

    public void SelectFanMode(string name, string? groupMatch)
    {
        if (ProfileLibrary.Find(_settings.Profiles, name) is null
            && StaticLibrary.Find(_settings.StaticPresets, name) is null) return;
        if (ManualModeName() == name) return;
        if (groupMatch is null) ApplyFanMode(name, manual: true);
        else
        {
            RememberManualMode(name);
            _store.QueueSave(_settings);
            _log.Write($"Режим «{name}» запомнен, сейчас действует авторежим по группе программ");
        }
    }

    public void UpdateProfiles(IReadOnlyList<CoolingProfile> profiles, string? groupMatch)
    {
        _settings.Profiles.Clear();
        _settings.Profiles.AddRange(profiles);
        NormalizeProfileGroups();

        if (groupMatch is null)
        {
            var manual = ManualModeName();
            if (IsStaticMode(manual)) _store.QueueSave(_settings);
            else
            {
                var profile = ProfileLibrary.Find(_settings.Profiles, manual)
                    ?? _settings.Profiles.FirstOrDefault();
                if (profile is not null) ApplyFanMode(profile.Name, manual: true);
            }
        }
        else ApplyDesiredMode(groupMatch, force: true);
    }

    public void UpdateStaticPresets(IReadOnlyList<StaticPreset> presets, string? groupMatch)
    {
        _settings.StaticPresets.Clear();
        _settings.StaticPresets.AddRange(presets);
        NormalizeProfileGroups();
        _store.QueueSave(_settings);
        if (AppliedMode is { Length: > 0 } name && IsStaticMode(name))
            ApplyFanMode(name, manual: groupMatch is null);
    }

    public void UpdateGroups(IReadOnlyList<ProfileGroup> groups)
    {
        _settings.ProfileGroups.Clear();
        _settings.ProfileGroups.AddRange(groups);
        NormalizeProfileGroups();
        _store.QueueSave(_settings);
    }

    public void ApplyDesiredMode(string? groupMatch, bool force = false)
    {
        var desired = groupMatch ?? ManualModeName();
        if (!force && desired == AppliedMode) return;
        ApplyFanMode(desired, manual: false);
    }

    private void ApplyFanMode(string name, bool manual)
    {
        var profile = ProfileLibrary.Find(_settings.Profiles, name);
        var preset = profile is null ? StaticLibrary.Find(_settings.StaticPresets, name) : null;
        if (profile is null && preset is null)
        {
            profile = _settings.Profiles.FirstOrDefault();
            if (profile is null) return;
            name = profile.Name;
        }

        AppliedMode = name;
        if (preset is not null)
        {
            if (manual) _settings.ActiveStaticPreset = name;
            var speeds = StaticLibrary.SpeedsOf(preset, ControllableFans());
            _store.QueueSave(_settings);
            _fans.SetStaticSpeeds(speeds);
            _log.Write($"Режим вентиляторов: {name} (фикс.)");
            return;
        }

        if (manual)
        {
            _settings.ActiveProfile = name;
            _settings.ActiveStaticPreset = "";
        }
        ProfileLibrary.Apply(profile!, _settings.FanRules);
        _store.QueueSave(_settings);
        _fans.SetStaticSpeeds(null);
        ConfigureRules();
        _log.Write($"Режим вентиляторов: {name}");
    }

    private void EnsureDefaultRules()
    {
        var changed = false;
        var number = 0;
        foreach (var fan in ControllableFans())
        {
            number++;
            if (_settings.FanRules.Any(rule => rule.FanId == fan.Id)) continue;
            var gpu = number > 1;
            var sensor = gpu
                ? _sensors.FirstOrDefault(reading => reading.Group == SensorGroup.GpuDiscrete
                    && reading.LegacyId != "gpu-mem")
                : _sensors.FirstOrDefault(reading => reading.Group == SensorGroup.Cpu);
            if (sensor is null) continue;
            _settings.FanRules.Add(new FanRule
            {
                FanId = fan.Id,
                SensorId = sensor.Id,
                EnterTemp = 75,
                FullSpeedTemp = gpu ? 105 : 100,
                Enabled = false
            });
            changed = true;
        }
        if (changed) _store.QueueSave(_settings);
    }

    private FanReading[] ControllableFans() => _fans.Readings.Where(fan => fan.Controllable).ToArray();

    private float? TemperatureOf(string sensorId)
    {
        foreach (var reading in _sensors)
            if (reading.Id == sensorId || reading.LegacyId == sensorId) return reading.Temperature;
        return null;
    }

    private bool IsStaticMode(string name) =>
        StaticLibrary.Find(_settings.StaticPresets, name) is not null
        && ProfileLibrary.Find(_settings.Profiles, name) is null;

    private void RememberManualMode(string name)
    {
        if (IsStaticMode(name)) _settings.ActiveStaticPreset = name;
        else
        {
            _settings.ActiveProfile = name;
            _settings.ActiveStaticPreset = "";
        }
    }

    private void NormalizeProfileGroups()
    {
        var modes = _settings.Profiles.Select(profile => profile.Name)
            .Concat(_settings.StaticPresets.Select(preset => preset.Name)).ToArray();
        var usedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (var index = 0; index < _settings.ProfileGroups.Count; index++)
        {
            var group = _settings.ProfileGroups[index];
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
            if (!modes.Contains(group.ProfileName)) group.ProfileName = modes.FirstOrDefault() ?? "";
            group.Programs = (group.Programs ?? [])
                .Select(program => program.Trim())
                .Where(program => program.Length > 0)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
        }
    }
}
