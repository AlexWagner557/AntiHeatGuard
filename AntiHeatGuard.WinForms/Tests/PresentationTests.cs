namespace SysTempControl.Tests;

public sealed class PresentationTests
{
    [Theory]
    [InlineData(DisplayMode.Tray)]
    [InlineData(DisplayMode.TrayAndWidget)]
    [InlineData(DisplayMode.Widget)]
    public void EveryModeHasFallbackWhenThereAreNoReadings(DisplayMode mode)
    {
        Assert.Empty(TrayPresentation.SensorIcons(mode, []));
        Assert.Equal("Anti Heat Guard", TrayPresentation.ThermometerText([]));
    }

    [Theory]
    [InlineData(DisplayMode.Tray)]
    [InlineData(DisplayMode.TrayAndWidget)]
    public void SensorIconsRespectSelectionAndKeepOneIconWhenAllAreDisabled(DisplayMode mode)
    {
        var first = SettingsTests.Reading("cpu");
        var second = SettingsTests.Reading("gpu");
        first.Enabled = false;

        Assert.Equal([second], TrayPresentation.SensorIcons(mode, [first, second]));
        second.Enabled = false;
        Assert.Equal([first], TrayPresentation.SensorIcons(mode, [first, second]));
        Assert.Equal([first, second], TrayPresentation.WidgetRows([first, second]));
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(126, 126)]
    [InlineData(127, 127)]
    [InlineData(128, 127)]
    public void TooltipHonorsWinFormsLimit(int length, int expected)
    {
        Assert.Equal(expected, TrayPresentation.LimitTooltip(new string('a', length)).Length);
    }

    [Fact]
    public void TooltipKeepsUnicodePairTogether()
    {
        var prefix = new string('a', 126);
        Assert.Equal(prefix, TrayPresentation.LimitTooltip(prefix + "🐈"));
    }

    [Fact]
    public void VerticalWidgetGrowsWhenTemperatureTextGrows()
    {
        var reading = SettingsTests.Reading("Temperature");
        var initial = CompactWidgetLayout.Measure([CompactWidgetLayout.TextRow.From(reading, false)],
            false, Measure);
        reading.Temperature = 100;
        Assert.False(initial.Matches([reading]));
        var expanded = CompactWidgetLayout.Measure([CompactWidgetLayout.TextRow.From(reading, false)],
            false, Measure);

        Assert.True(expanded.Matches([reading]));
        Assert.True(expanded.Size.Width > initial.Size.Width);
        Assert.Equal(initial.Size.Height, expanded.Size.Height);
    }

    [Fact]
    public void HorizontalWidgetKeepsTheSameSlotsWhenReadingsChange()
    {
        var fan = new FanReading { Id = "fan", DisplayName = "Fan", ShortName = "Fan1" };
        var cpu = SettingsTests.Reading("cpu");
        IDisplayRow[] rows = [fan, cpu];
        CompactWidgetLayout Layout() => CompactWidgetLayout.Measure(
            rows.Select(row => CompactWidgetLayout.TextRow.From(row, true)).ToArray(), true, Measure);
        var initial = Layout();
        foreach (var rpm in new float?[] { 0, 999, 1111, 1888, 6234, 10000, null })
        {
            fan.Rpm = rpm;
            cpu.Temperature = rpm is null ? null : rpm >= 1888 ? 100.1f : 9.9f;
            Assert.True(initial.Matches(rows));
            var updated = Layout();
            Assert.Equal(initial.Size, updated.Size);
            Assert.Equal(initial.Entries[0].After, updated.Entries[0].After);
            Assert.Equal(initial.Entries[1].Name, updated.Entries[1].Name);
        }
        Assert.False(initial.Matches([cpu, fan]));
    }

    [Fact]
    public void HorizontalLayoutIncludesSeparatorWhileVerticalIncreasesHeight()
    {
        CompactWidgetLayout.TextRow[] rows = [new("CPU ", "100.0 C"), new("GPU ", "97.1 C")];
        var horizontal = CompactWidgetLayout.Measure(rows, true, Measure);
        var vertical = CompactWidgetLayout.Measure(rows, false, Measure);

        Assert.True(horizontal.Size.Width > vertical.Size.Width);
        Assert.True(horizontal.Size.Height < vertical.Size.Height);
        Assert.NotNull(horizontal.Entries[0].After);
        Assert.Null(vertical.Entries[0].After);
    }

    [Fact]
    public void PastMonitorPositionFallsBackButValidNegativeLocationIsKept()
    {
        var primary = new Rectangle(0, 0, 1920, 1080);
        var secondary = new Rectangle(-1200, 0, 1200, 1000);
        var location = new Point(-600, 80);
        var size = new Size(270, 100);

        Assert.Equal(location, WidgetWindow.ResolveLocation(location, size, primary, [primary, secondary]));
        Assert.Equal(new Point(1626, 24), WidgetWindow.ResolveLocation(location, size, primary, [primary]));
    }

    [Fact]
    public void IconKeyIsEqualOnlyWhenRenderedTextAndColorAreEqual()
    {
        float[] thresholds = [40, 55, 70, 82, 95];
        Assert.Equal(IconVisual.From(30f, thresholds), IconVisual.From(30.1f, thresholds));
        Assert.NotEqual(IconVisual.From(30f, thresholds), IconVisual.From(31f, thresholds));
        Assert.NotEqual(IconVisual.From(60f, thresholds), IconVisual.From(60.4f, thresholds));
        Assert.NotEqual(IconVisual.From(null, thresholds), IconVisual.From(30f, thresholds));
    }

    [Fact]
    public void RendererProducesAnOwned32PixelIcon()
    {
        using var bitmap = IconRenderer.RenderBitmap(42f, Color.CornflowerBlue);
        using var icon = IconRenderer.CreateOwnedIcon(bitmap);
        using var copy = icon.ToBitmap();
        Assert.Equal(new Size(32, 32), copy.Size);
        Assert.Equal(Color.CornflowerBlue.ToArgb(), copy.GetPixel(16, 2).ToArgb());
    }

    [Theory]
    [InlineData("0", false)]
    [InlineData("-1", false)]
    [InlineData("2147484", false)]
    [InlineData("12", true)]
    [InlineData("2147483", true)]
    public void SelfTestIntervalCannotOverflow(string seconds, bool valid)
    {
        Assert.Equal(valid, SysTempControl.Program.TryGetExitInterval(seconds, out var interval));
        Assert.Equal(valid ? int.Parse(seconds) * 1000 : 0, interval);
    }

    private static float Measure(string text, bool isValue) => text.Length * (isValue ? 11 : 8);
}
