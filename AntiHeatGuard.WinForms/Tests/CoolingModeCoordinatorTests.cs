namespace SysTempControl.Tests;

public sealed class CoolingModeCoordinatorTests
{
    [Fact]
    public void AutomaticGroupModeDoesNotOverwriteManualChoice()
    {
        var settings = Settings();
        var fans = new FakeFanService();
        var coordinator = Coordinator(settings, fans);
        coordinator.Initialize();
        coordinator.SelectFanMode(ProfileLibrary.Aggressive, groupMatch: null);

        coordinator.ApplyDesiredMode(ProfileLibrary.Optimal);
        Assert.Equal(ProfileLibrary.Optimal, coordinator.AppliedMode);
        Assert.Equal(ProfileLibrary.Aggressive, coordinator.ManualModeName());

        coordinator.SelectFanMode(ProfileLibrary.Moderate, ProfileLibrary.Optimal);
        Assert.Equal(ProfileLibrary.Moderate, coordinator.ManualModeName());
        Assert.Equal(ProfileLibrary.Optimal, coordinator.AppliedMode);

        coordinator.ApplyDesiredMode(null);
        Assert.Equal(ProfileLibrary.Moderate, coordinator.AppliedMode);
    }

    [Fact]
    public void DeletingManualProfileDuringAutomaticModeRestoresAnExistingProfile()
    {
        var settings = Settings();
        settings.ActiveProfile = ProfileLibrary.Optimal;
        var coordinator = Coordinator(settings, new FakeFanService());
        coordinator.Initialize();
        coordinator.ApplyDesiredMode(ProfileLibrary.Aggressive);

        coordinator.UpdateProfiles(settings.Profiles.Where(p => p.Name != ProfileLibrary.Optimal).ToArray(),
            ProfileLibrary.Aggressive);

        Assert.Equal(ProfileLibrary.Aggressive, coordinator.AppliedMode);
        Assert.Equal(ProfileLibrary.Moderate, settings.ActiveProfile);
        coordinator.ApplyDesiredMode(null);
        Assert.Equal(settings.ActiveProfile, coordinator.AppliedMode);
    }

    [Fact]
    public void LegacyStaticChoiceIsIgnoredAndDynamicProfileRemainsActive()
    {
        var settings = Settings();
        var fans = new FakeFanService();
        var legacyName = settings.StaticPresets[0].Name;
        settings.ActiveStaticPreset = legacyName;
        settings.ActiveProfile = ProfileLibrary.Optimal;
        var coordinator = Coordinator(settings, fans);
        coordinator.Initialize();

        coordinator.SelectFanMode(legacyName, groupMatch: null);

        Assert.Equal(legacyName, settings.ActiveStaticPreset);
        Assert.Equal(ProfileLibrary.Optimal, settings.ActiveProfile);
        Assert.Null(fans.StaticSpeeds);
        Assert.Equal(ProfileLibrary.Optimal, coordinator.AppliedMode);
        Assert.Equal(ProfileLibrary.Optimal, coordinator.ManualModeName());
    }

    [Fact]
    public void ActiveProfileControlsCpuAndGpuBoostIndependently()
    {
        var settings = Settings();
        settings.FanRules.AddRange(
        [
            new FanRule { FanId = "fan-cpu", SensorId = "cpu" },
            new FanRule { FanId = "fan-gpu", SensorId = "gpu" }
        ]);
        settings.ActiveProfile = settings.Profiles[0].Name;
        settings.Profiles[0].CpuBoostEnabled = false;
        settings.Profiles[0].GpuBoostEnabled = true;
        var coordinator = Coordinator(settings, new FakeFanService(),
        [
            Sensor("cpu", SensorGroup.Cpu),
            Sensor("gpu", SensorGroup.GpuDiscrete)
        ]);

        coordinator.Initialize();

        Assert.False(settings.FanRules[0].Enabled);
        Assert.True(settings.FanRules[1].Enabled);

        settings.Profiles[1].CpuBoostEnabled = true;
        settings.Profiles[1].GpuBoostEnabled = false;
        coordinator.SelectFanMode(settings.Profiles[1].Name, groupMatch: null);

        Assert.True(settings.FanRules[0].Enabled);
        Assert.False(settings.FanRules[1].Enabled);
    }

    [Fact]
    public void GroupsAreNormalizedWithoutUi()
    {
        var settings = Settings();
        var coordinator = Coordinator(settings, new FakeFanService());
        coordinator.Initialize();
        coordinator.UpdateGroups(
        [
            new ProfileGroup { Name = " Игры ", ProfileName = "missing", Programs = [" game.exe ", "game.exe", " "] },
            new ProfileGroup { Name = "Игры", ProfileName = ProfileLibrary.Optimal, Programs = [] }
        ]);

        Assert.Equal("Игры", settings.ProfileGroups[0].Name);
        Assert.Equal("Игры (2)", settings.ProfileGroups[1].Name);
        Assert.Equal(["game.exe"], settings.ProfileGroups[0].Programs);
        Assert.Equal(settings.Profiles[0].Name, settings.ProfileGroups[0].ProfileName);
    }

    private static AppSettings Settings()
    {
        var settings = new AppSettings();
        SettingsNormalization.Apply(settings);
        return settings;
    }

    private static SensorReading Sensor(string id, SensorGroup group) => new()
    {
        Id = id,
        DisplayName = id,
        ShortName = id,
        Group = group,
        Thresholds = [40, 60, 75, 85, 95]
    };

    private static CoolingModeCoordinator Coordinator(AppSettings settings, IFanControlService fans,
        IReadOnlyList<SensorReading>? sensors = null) =>
        new(settings, new FakeSensors(sensors ?? []), fans, new FakeSettingsStore(), new FakeDiagnosticLog());

    [Fact]
    public void CoolingReadsPublishedTemperaturesBeforeUiAppliesThem()
    {
        var settings = Settings();
        settings.FanRules.Add(new FanRule { FanId = "fan", SensorId = "cpu" });
        var cpu = Sensor("cpu", SensorGroup.Cpu);
        cpu.Temperature = 40;
        var sensors = new FakeSensors([cpu]);
        var fans = new FakeFanService();
        var coordinator = new CoolingModeCoordinator(settings, sensors, fans,
            new FakeSettingsStore(), new FakeDiagnosticLog());
        coordinator.Initialize();

        sensors.Snapshots.SamplingBuffer[0] = 90;
        sensors.Snapshots.Publish();
        Assert.Equal(40f, cpu.Temperature);
        Assert.Equal(90f, fans.TemperatureOf!("cpu"));
        Assert.Null(fans.TemperatureOf("unknown"));
    }

    private sealed class FakeSensors(IReadOnlyList<SensorReading> readings) : ISensorService
    {
        internal TemperatureSnapshots Snapshots { get; } = new(readings.Count);
        public IReadOnlyList<SensorReading> Readings => readings;
        public IReadOnlyList<HardwareDevice> Devices => [];
        public float? LatestTemperature(int index) => Snapshots.Latest(index);
        public event Action? Changed { add { } remove { } }
        public bool ApplyLatest() => Snapshots.ApplyTo(Readings);
        public void StartPolling(int intervalMs = 2000) { }
        public Task StopAsync() => Task.CompletedTask;
    }

    private sealed class FakeSettingsStore : ISettingsStore
    {
        public Task<AppSettings> LoadAsync() => Task.FromResult(new AppSettings());
        public void QueueSave(AppSettings settings) { }
        public Task FlushAsync() => Task.CompletedTask;
    }

    private sealed class FakeDiagnosticLog : IDiagnosticLog
    {
        public void SetEnabled(bool enabled) { }
        public void Write(string line) { }
        public Task StopAsync() => Task.CompletedTask;
    }

    private sealed class FakeFanService : IFanControlService
    {
        internal IReadOnlyDictionary<string, int>? StaticSpeeds { get; private set; }
        public IReadOnlyList<FanReading> Readings { get; } = [];
        public Func<string, float?>? TemperatureOf { get; private set; }
        public void Configure(IReadOnlyList<FanRule> rules, Func<string, float?> temperatureOf) =>
            TemperatureOf = temperatureOf;
        public void SetStaticSpeeds(IReadOnlyDictionary<string, int>? speeds) => StaticSpeeds = speeds;
    }
}
