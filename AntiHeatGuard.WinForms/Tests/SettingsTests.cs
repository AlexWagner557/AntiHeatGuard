using System.Text.Json;

namespace SysTempControl.Tests;

public sealed class SettingsTests : IDisposable
{
    private readonly string _temp = Directory.CreateTempSubdirectory("tray-settings-").FullName;
    [Fact]
    public void DefaultsKeepNewSensorsEnabled()
    {
        var settings = new AppSettings();
        var reading = Reading("cpu");
        settings.ApplyTo([reading]);

        Assert.True(reading.Enabled);
        Assert.Equal("Tray", settings.Mode);
        Assert.Equal("Full", settings.WidgetStyle);
        Assert.Equal("ru", settings.Language);
    }

    [Fact]
    public void ExplicitNullKeepsSensorEnabled()
    {
        var settings = JsonSerializer.Deserialize<AppSettings>("""{"DisabledSensorIds":null}""")!;
        var reading = Reading("cpu");

        settings.ApplyTo([reading]);

        Assert.True(reading.Enabled);
    }

    [Fact]
    public void DisabledSensorsRoundTripById()
    {
        var settings = new AppSettings();
        var cpu = Reading("cpu");
        cpu.Enabled = false;
        settings.CaptureFrom([cpu, Reading("ram")]);

        var restored = JsonSerializer.Deserialize<AppSettings>(JsonSerializer.Serialize(settings))!;
        var freshCpu = Reading("cpu");
        var newGpu = Reading("gpu");
        restored.ApplyTo([freshCpu, newGpu]);

        Assert.Equal(["cpu"], restored.DisabledSensorIds);
        Assert.False(freshCpu.Enabled);
        Assert.True(newGpu.Enabled);
    }

    [Theory]
    [InlineData("{}", "Tray")]
    [InlineData("{\"Mode\":null,\"WidgetStyle\":null,\"Language\":null,\"UiAccent\":null,\"DisabledSensorIds\":null}", "Tray")]
    [InlineData("{\"Mode\":\"Widget\",\"FutureSetting\":5}", "Widget")]
    [InlineData("{invalid json", "Tray")]
    public async Task LoadHandlesMissingNullAndInvalidFields(string json, string expectedMode)
    {
        var path = Path.Combine(_temp, "settings.json");
        File.WriteAllText(path, json);

        var settings = await new SettingsStore(path).LoadAsync();

        Assert.Equal(expectedMode, settings.Mode);
        Assert.Equal("Full", settings.WidgetStyle);
        Assert.Equal("ru", settings.Language);
        Assert.Equal("", settings.UiAccent);
        Assert.Empty(settings.DisabledSensorIds);
        Assert.NotEmpty(settings.Profiles);
        Assert.NotEmpty(settings.StaticPresets);
    }

    [Fact]
    public async Task MissingFileCreatesCompleteDefaults()
    {
        var settings = await new SettingsStore(Path.Combine(_temp, "missing.json")).LoadAsync();

        Assert.NotEmpty(settings.Profiles);
        Assert.NotEmpty(settings.StaticPresets);
        Assert.Equal(ProfileLibrary.Optimal, settings.ActiveProfile);
    }

    [Theory]
    [InlineData("[]")]
    [InlineData("[\"cpu\"]")]
    public async Task LegacyEnabledListMigratesExactlyOnce(string legacy)
    {
        var path = Path.Combine(_temp, "settings.json");
        File.WriteAllText(path, "{\"EnabledSensorIds\":" + legacy + ",\"DisabledSensorIds\":[\"cpu\"]}");
        var store = new SettingsStore(path);

        var migrated = await store.LoadAsync();
        Assert.Null(migrated.EnabledSensorIds);
        Assert.Empty(migrated.DisabledSensorIds);
        migrated.DisabledSensorIds.Add("gpu-core");
        store.QueueSave(migrated);
        await store.FlushAsync();

        Assert.Equal(["gpu-core"], (await store.LoadAsync()).DisabledSensorIds);
    }

    [Fact]
    public async Task FailedReplacementLeavesOriginalBytesAndCleansTemporaryFile()
    {
        var path = Path.Combine(_temp, "settings.json");
        var store = new SettingsStore(path);
        Assert.True(await store.WriteAsync("""{"Mode":"Widget"}"""));
        var before = File.ReadAllBytes(path);

        Assert.False(await store.WriteAsync("""{"Mode":"Tray"}""", (_, _) => throw new IOException("test failure")));

        Assert.Equal(before, File.ReadAllBytes(path));
        Assert.Single(Directory.GetFiles(_temp));
    }

    [Fact]
    public void LegacyGroupCanBeSplitIntoIndependentGpuPreferences()
    {
        var settings = new AppSettings { DisabledSensorIds = ["gpu-core", "offline-disk"] };
        var first = Reading("gpu-core:/gpu/0", "gpu-core");
        var second = Reading("gpu-core:/gpu/1", "gpu-core");
        settings.ApplyTo([first, second]);
        Assert.False(first.Enabled);
        Assert.False(second.Enabled);

        first.Enabled = true;
        settings.CaptureFrom([first, second]);
        settings.ApplyTo([first, second]);
        Assert.True(first.Enabled);
        Assert.False(second.Enabled);
        Assert.Equal(["offline-disk", second.Id], settings.DisabledSensorIds);
    }

    [Fact]
    public async Task FlushingSavesMostRecentChange()
    {
        var store = new SettingsStore(Path.Combine(_temp, "settings.json"));
        var settings = new AppSettings();

        for (var index = 0; index < 100; index++)
        {
            settings.WidgetLeft = index;
            store.QueueSave(settings);
        }

        await store.FlushAsync();
        Assert.Equal(99, (await store.LoadAsync()).WidgetLeft);
        Assert.Single(Directory.GetFiles(_temp));
    }

    [Fact]
    public async Task WidgetPositionStyleAndGroupsRoundTrip()
    {
        var store = new SettingsStore(Path.Combine(_temp, "settings.json"));
        var settings = new AppSettings
        {
            WidgetLeft = -1800,
            WidgetTop = 140,
            WidgetStyle = "CompactVertical",
            Mode = "TrayAndWidget",
            ProfileGroups =
            [
                new ProfileGroup
                {
                    Name = "Игры",
                    ProfileName = ProfileLibrary.Aggressive,
                    Programs = ["game.exe", "launcher"]
                }
            ]
        };

        store.QueueSave(settings);
        await store.FlushAsync();
        var restored = await store.LoadAsync();

        Assert.Equal(-1800, restored.WidgetLeft);
        Assert.Equal(140, restored.WidgetTop);
        Assert.Equal("CompactVertical", restored.WidgetStyle);
        Assert.Equal("TrayAndWidget", restored.Mode);
        var group = Assert.Single(restored.ProfileGroups);
        Assert.Equal("Игры", group.Name);
        Assert.Equal(ProfileLibrary.Aggressive, group.ProfileName);
        Assert.Equal(["game.exe", "launcher"], group.Programs);
    }

    [Fact]
    public void CopyFromIncludesAccentOnlyAppearance()
    {
        var settings = new AppSettings();

        settings.CopyFrom(new AppSettings
        {
            UiAccent = "#F59E42",
            UiAccentOnly = true,
            WidgetShadow = false
        });

        Assert.Equal("#F59E42", settings.UiAccent);
        Assert.True(settings.UiAccentOnly);
        Assert.False(settings.WidgetShadow);
    }

    public void Dispose() => Directory.Delete(_temp, recursive: true);

    internal static SensorReading Reading(string id, string? legacyId = null) => new()
    {
        Id = id,
        LegacyId = legacyId,
        DisplayName = id,
        ShortName = id,
        Group = SensorGroup.Cpu,
        Thresholds = [40, 55, 70, 82, 95]
    };
}
