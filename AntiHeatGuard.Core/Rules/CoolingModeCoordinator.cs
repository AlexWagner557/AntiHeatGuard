namespace SysTempControl;

internal interface ICoolingModeCoordinator
{
    string? AppliedMode { get; }
    void Initialize();
    string ManualModeName();
    void ConfigureRules();
    void SelectFanMode(string name, string? groupMatch);
    void UpdateProfiles(IReadOnlyList<CoolingProfile> profiles, string? groupMatch);
    void UpdateGroups(IReadOnlyList<ProfileGroup> groups);
    void ApplyDesiredMode(string? groupMatch, bool force = false);
}

/// <summary>Доменный сервис режимов охлаждения, не знающий об окнах и трее.</summary>
internal sealed class CoolingModeCoordinator(
    AppSettings _settings,
    ISensorService? sensors,
    IFanControlService _fans,
    ISettingsStore _store,
    IDiagnosticLog _log) : ICoolingModeCoordinator
{

    private readonly IReadOnlyList<SensorReading> _sensors = sensors?.Readings ?? [];

    public string? AppliedMode { get; private set; }

    public void Initialize()
    {
        EnsureDefaultRules();
        NormalizeProfileGroups();
        ApplyFanMode(ManualModeName(), manual: true);
    }

    public string ManualModeName() => _settings.ActiveProfile;

    public void ConfigureRules() => _fans.Configure(_settings.FanRules, TemperatureOf);

    public void SelectFanMode(string name, string? groupMatch)
    {
        if (ProfileLibrary.Find(_settings.Profiles, name) is null) return;
        if (ManualModeName() == name) return;
        if (groupMatch is null) ApplyFanMode(name, manual: true);
        else
        {
            _settings.ActiveProfile = name;
            _store.QueueSave(_settings);
            _log.Write($"Режим «{name}» запомнен, сейчас действует авторежим по группе программ");
        }
    }

    public void UpdateProfiles(IReadOnlyList<CoolingProfile> profiles, string? groupMatch)
    {
        _settings.Profiles.Clear();
        _settings.Profiles.AddRange(profiles);
        NormalizeProfileGroups();

        // Ручной профиль могли удалить во время действия группы программ.
        if (ProfileLibrary.Find(_settings.Profiles, ManualModeName()) is null
            && _settings.Profiles.Count > 0)
            _settings.ActiveProfile = _settings.Profiles[0].Name;
        ApplyDesiredMode(groupMatch, force: true);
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
        var desired = ProfileLibrary.Find(_settings.Profiles, groupMatch)?.Name ?? ManualModeName();
        if (!force && desired == AppliedMode) return;
        ApplyFanMode(desired, manual: false);
    }

    private void ApplyFanMode(string name, bool manual)
    {
        var profile = ProfileLibrary.Find(_settings.Profiles, name)
            ?? _settings.Profiles.FirstOrDefault();
        if (profile is null) return;
        name = profile.Name;

        AppliedMode = name;
        if (manual) _settings.ActiveProfile = name;
        ProfileLibrary.Apply(profile, _settings.FanRules);
        foreach (var rule in _settings.FanRules)
            rule.Enabled = IsGpuRule(rule) ? profile.GpuBoostEnabled : profile.CpuBoostEnabled;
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
        for (var index = 0; index < _sensors.Count; index++)
        {
            var reading = _sensors[index];
            if (reading.Id == sensorId || reading.LegacyId == sensorId)
                return sensors?.LatestTemperature(index);
        }
        return null;
    }

    private bool IsGpuRule(FanRule rule) => _sensors.Any(reading =>
        (reading.Id == rule.SensorId || reading.LegacyId == rule.SensorId)
        && reading.Group == SensorGroup.GpuDiscrete);

    private void NormalizeProfileGroups()
    {
        var modes = _settings.Profiles.Select(profile => profile.Name).ToArray();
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
