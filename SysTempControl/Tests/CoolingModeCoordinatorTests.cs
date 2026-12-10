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
    }

    [Fact]
    public void StaticChoiceIsAppliedThroughFanContract()
    {
        var settings = Settings();
        var fans = new FakeFanService();
        var coordinator = Coordinator(settings, fans);
        coordinator.Initialize();
        var preset = settings.StaticPresets[0];

        coordinator.SelectFanMode(preset.Name, groupMatch: null);

        Assert.Equal(preset.Name, settings.ActiveStaticPreset);
        Assert.NotNull(fans.StaticSpeeds);
        Assert.Equal(preset.Name, coordinator.AppliedMode);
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

    private static CoolingModeCoordinator Coordinator(AppSettings settings, IFanControlService fans) =>
        new(settings, [], fans, new FakeSettingsStore(), new FakeDiagnosticLog());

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
        public void Configure(IReadOnlyList<FanRule> rules, Func<string, float?> temperatureOf) { }
        public void SetStaticSpeeds(IReadOnlyDictionary<string, int>? speeds) => StaticSpeeds = speeds;
    }
}
