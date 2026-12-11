namespace SysTempControl.Tests;

public sealed class ProfileLibraryTests
{
    [Fact]
    public void DefaultsProvideThreeDistinctProfiles()
    {
        var profiles = ProfileLibrary.Defaults();

        Assert.Equal(3, profiles.Count);
        Assert.Equal([ProfileLibrary.Moderate, ProfileLibrary.Optimal, ProfileLibrary.Aggressive],
            profiles.Select(profile => profile.Name));
        Assert.All(profiles, profile =>
        {
            Assert.True(profile.EnterTemp < profile.FullSpeedTemp);
            Assert.True(profile.MinPercent <= profile.MaxPercent);
        });
    }

    [Fact]
    public void ApplyCopiesNumbersButKeepsBindingsAndState()
    {
        var profile = new CoolingProfile
        {
            Name = "Тестовый",
            EnterTemp = 70,
            FullSpeedTemp = 95,
            MinPercent = 45,
            MaxPercent = 90,
            BaselinePercent = 30,
            ArmSeconds = 4,
            DropConfirmSeconds = 6,
            ReleaseSeconds = 45,
            RampUpSeconds = 12,
            RampDownSeconds = 18,
            EasingCurve = "easeInOutCubic"
        };
        var rule = new FanRule
        {
            FanId = "msi-fan:1",
            SensorId = "cpu",
            Enabled = false,
            EnterTemp = 75,
            MinPercent = 60,
            MaxPercent = 100
        };

        ProfileLibrary.Apply(profile, [rule]);

        Assert.Equal("msi-fan:1", rule.FanId);
        Assert.Equal("cpu", rule.SensorId);
        Assert.False(rule.Enabled);
        Assert.Equal(70, rule.EnterTemp);
        Assert.Equal(95, rule.FullSpeedTemp);
        Assert.Equal(45, rule.MinPercent);
        Assert.Equal(90, rule.MaxPercent);
        Assert.Equal(30, rule.BaselinePercent);
        Assert.Equal(4, rule.ArmSeconds);
        Assert.Equal(6, rule.DropConfirmSeconds);
        Assert.Equal(45, rule.ReleaseSeconds);
        Assert.Equal(12, rule.RampUpSeconds);
        Assert.Equal(18, rule.RampDownSeconds);
        Assert.Equal("easeInOutCubic", rule.EasingCurve);
    }

    [Fact]
    public void FindMatchesByNameAndIgnoresUnknown()
    {
        var profiles = ProfileLibrary.Defaults();

        Assert.Same(profiles[1], ProfileLibrary.Find(profiles, ProfileLibrary.Optimal));
        Assert.Null(ProfileLibrary.Find(profiles, "Несуществующий"));
        Assert.Null(ProfileLibrary.Find(profiles, null));
    }

    [Fact]
    public void NormalizeNamesFillsEmptyAndSeparatesDuplicates()
    {
        List<CoolingProfile> profiles =
        [
            new() { Name = "" },
            new() { Name = "Игровой" },
            new() { Name = "Игровой" },
            new() { Name = "  Тихий  " },
        ];

        ProfileLibrary.NormalizeNames(profiles);

        Assert.Equal(["Режим 1", "Игровой", "Игровой (2)", "Тихий"],
            profiles.Select(profile => profile.Name));
    }
}
