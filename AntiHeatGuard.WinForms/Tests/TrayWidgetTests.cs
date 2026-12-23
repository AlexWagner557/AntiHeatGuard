using System.Text.Json;

namespace SysTempControl.Tests;

public sealed class TrayWidgetTests
{
    [Theory]
    [InlineData("Widget")]
    [InlineData("TrayAndWidget")]
    public void TemperatureToggleRestoresTrayPreferenceAfterRestart(string mode)
    {
        var settings = new AppSettings { Mode = mode, ResourcesEnabled = true };
        settings.SetTemperatureWidget(false);
        Assert.Equal("Tray", settings.Mode);
        var restored = new AppSettings();
        restored.CopyFrom(JsonSerializer.Deserialize<AppSettings>(JsonSerializer.Serialize(settings))!);
        restored.SetTemperatureWidget(true);
        Assert.Equal(mode, restored.Mode);
        Assert.True(restored.ResourcesEnabled);
    }

    [Fact]
    public void TurningOnTemperatureFromTrayKeepsExistingTrayIcons()
    {
        var settings = new AppSettings();
        settings.SetTemperatureWidget(true);
        Assert.Equal("TrayAndWidget", settings.Mode);
        Assert.False(settings.ResourcesEnabled);
    }

    [Fact]
    public void OnlyOneInstanceCanRunAndClosingItAllowsRestart()
    {
        var key = $@"Local\AHG-Test-{Guid.NewGuid():N}";
        using (var first = SingleInstance.TryAcquire(key))
        {
            Assert.NotNull(first);
            using var second = SingleInstance.TryAcquire(key);
            Assert.Null(second);
        }

        using var restarted = SingleInstance.TryAcquire(key);
        Assert.NotNull(restarted);
    }

    [Theory]
    [InlineData("ru", "Ресурсы", "Температура", "Включить виджет", "Показать")]
    [InlineData("en", "Resources", "Temperature", "Enable widget", "Show")]
    public void BothWidgetMenusAreLocalized(string code, string resources, string temperature, string enable, string show)
    {
        var strings = Strings.Load(code);
        Assert.Equal(resources, strings.T("ui.resources"));
        Assert.Equal(temperature, strings.T("menu.temperature"));
        Assert.Equal(enable, strings.T("menu.enableWidget"));
        Assert.Equal(show, strings.T("menu.show"));
    }
}
