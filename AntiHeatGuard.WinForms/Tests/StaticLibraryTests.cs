namespace SysTempControl.Tests;

public sealed class StaticLibraryTests
{
    private static FanReading Fan(string id, bool controllable = true) => new()
    {
        Id = id,
        DisplayName = id,
        ShortName = id,
        Controllable = controllable
    };

    [Fact]
    public void DefaultsProvideFourPresets()
    {
        var presets = StaticLibrary.Defaults();

        Assert.Equal([StaticLibrary.Quiet, StaticLibrary.Medium,
            StaticLibrary.Loud, StaticLibrary.Max], presets.Select(preset => preset.Name));
        Assert.Equal([30f, 50f, 75f, 100f], presets.Select(preset => preset.DefaultPercent));
    }

    [Fact]
    public void EnsureFansFillsMissingAndPrunesStale()
    {
        var preset = new StaticPreset
        {
            Name = "Тест",
            DefaultPercent = 40,
            PerFan = new Dictionary<string, float> { ["msi-fan:1"] = 55, ["stale"] = 10 }
        };
        var presets = new List<StaticPreset> { preset };
        FanReading[] fans = [Fan("msi-fan:1"), Fan("msi-fan:2")];

        var changed = StaticLibrary.EnsureFans(presets, fans);

        Assert.True(changed);
        Assert.Equal(55f, preset.PerFan["msi-fan:1"]);
        Assert.Equal(40f, preset.PerFan["msi-fan:2"]);
        Assert.False(preset.PerFan.ContainsKey("stale"));

        Assert.False(StaticLibrary.EnsureFans(presets, fans));
    }

    [Fact]
    public void SpeedsOfUsesPerFanAndFallsBackToDefault()
    {
        var preset = new StaticPreset
        {
            Name = "Тест",
            DefaultPercent = 40,
            PerFan = new Dictionary<string, float> { ["msi-fan:1"] = 65 }
        };
        FanReading[] fans = [Fan("msi-fan:1"), Fan("msi-fan:2")];

        var speeds = StaticLibrary.SpeedsOf(preset, fans);

        Assert.Equal(65, speeds["msi-fan:1"]);
        Assert.Equal(40, speeds["msi-fan:2"]);
    }
}
