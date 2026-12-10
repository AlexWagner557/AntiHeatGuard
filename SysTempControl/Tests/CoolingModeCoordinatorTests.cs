namespace SysTempControl.Tests;

public sealed class CoolingModeCoordinatorTests
{
    [Fact]
    public void AutomaticGroupModeDoesNotOverwriteManualChoice()
    {
        var settings = Settings();
        var fans = new FakeFanService();
        var coordinator = new CoolingModeCoordinator(settings, [], fans, () => { }, _ => { });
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
        var coordinator = new CoolingModeCoordinator(settings, [], fans, () => { }, _ => { });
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
        var coordinator = new CoolingModeCoordinator(settings, [], new FakeFanService(), () => { }, _ => { });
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

    private sealed class FakeFanService : IFanControlService
    {
        internal IReadOnlyDictionary<string, int>? StaticSpeeds { get; private set; }
        public IReadOnlyList<FanReading> Readings { get; } = [];
        public void Configure(IReadOnlyList<FanRule> rules, Func<string, float?> temperatureOf) { }
        public void SetStaticSpeeds(IReadOnlyDictionary<string, int>? speeds) => StaticSpeeds = speeds;
    }
}
