namespace SysTempControl.Tests;

public sealed class ResourceWidgetTests
{
    [Fact]
    public void BothWindowsKeepIndependentLayoutsAndPositionsAfterImport()
    {
        var settings = new AppSettings();
        Assert.False(settings.ResourcesEnabled);
        settings.CopyFrom(new AppSettings
        {
            ResourcesEnabled = true, ResourcesStyle = "CompactH",
            ResourcesLeft = -400, ResourcesTop = 32, WidgetLeft = 12, WidgetStyle = "Full"
        });
        Assert.True(settings.ResourcesEnabled);
        Assert.Equal(("CompactH", -400, 32), (settings.ResourcesStyle, settings.ResourcesLeft, settings.ResourcesTop));
        Assert.Equal(("Full", 12), (settings.WidgetStyle, settings.WidgetLeft));
        Assert.Equal("3.2.1", typeof(AppSettings).Assembly.GetCustomAttributesData()
            .Single(a => a.AttributeType == typeof(System.Reflection.AssemblyInformationalVersionAttribute))
            .ConstructorArguments[0].Value?.ToString()?.Split('+')[0]);
    }

    [Fact]
    public void FullResourcesHaveHistoryAndCompactModesOnlyShowNumbers()
    {
        var cpu = new ResourceReading(ResourceKind.Cpu, "CPU", "CPU");
        using var widget = new WidgetViewModel([cpu]);
        var row = widget.Rows.Single();
        Assert.True(row.ShowGraph);
        Assert.False(row.IsFull);
        Assert.Equal("—", row.CompactValueText);
        cpu.Apply(new ResourceSample(22, 4.2));
        Assert.Contains("22%", row.ValueText);
        Assert.Equal("22%", row.CompactValueText);
        foreach (var style in new[] { "CompactH", "CompactV" })
        {
            widget.SetLayout(style);
            Assert.True(row.IsCompact);
            Assert.False(row.ShowGraph);
            var width = row.CompactWidthSample;
            cpu.Apply(new ResourceSample(100));
            Assert.Equal(width, row.CompactWidthSample);
        }
        widget.SetLayout("Full");
        Assert.True(row.ShowGraph);
        for (int i = 0; i < 65; i++) cpu.Apply(new ResourceSample(i));
        Assert.Equal(60, cpu.History.Count);
        Assert.Equal(5, cpu.History[0]);
        Assert.Equal(64, cpu.History[59]);
        cpu.Apply(default);
        Assert.Equal("—", row.CompactValueText);
        Assert.Null(cpu.History[59]);
    }

    [Fact]
    public void BothCompactLayoutsShowRatesAndOnlyHorizontalAddsGraph()
    {
        var cpu = new ResourceReading(ResourceKind.Cpu, "CPU", "CPU");
        var net = new ResourceReading(ResourceKind.Network, "Eth01", "Ethernet");
        using var widget = new WidgetViewModel([cpu, net]);
        foreach (var style in new[] { "CompactV", "CompactH" })
        {
            widget.SetLayout(style);
            var widths = widget.Rows.Select(row => row.CompactWidthSample).ToArray();
            Assert.Equal("100%", widths[0]);
            Assert.False(widget.Rows[0].ShowGraph);
            Assert.Equal(style == "CompactH", widget.Rows[1].ShowGraph);
            Assert.Equal("↓0.0M ↑0.0M", widths[1]);
            Assert.Equal(28, widget.Rows[1].RowHeight);
            net.Apply(new ResourceSample(998000, 740000));
            cpu.Apply(new ResourceSample(100));
            Assert.Equal(widths, widget.Rows.Select(row => row.CompactWidthSample));
            Assert.Contains("998", widget.Rows[1].ValueText);
            Assert.Contains("740", widget.Rows[1].ValueText);
        }
    }

    [Fact]
    public void FullGpuShowsMemoryLikeRamAndCompactKeepsOnlyEngineLoad()
    {
        var gpu = new ResourceReading(ResourceKind.Gpu, "GPU", "RTX");
        var ram = new ResourceReading(ResourceKind.Memory, "RAM", "RAM");
        using var widget = new WidgetViewModel([gpu, ram]);
        var row = widget.Rows[0];
        var sample = new ResourceSample(42, 6.5, 8);
        gpu.Apply(sample);
        ram.Apply(sample);
        Assert.Equal(widget.Rows[1].ValueText, row.ValueText);
        Assert.Equal($"{6.5:F1}/{8:F1} GB  (42%)", row.ValueText);
        gpu.Apply(new ResourceSample(42, 7, 8));
        Assert.Equal($"{7:F1}/{8:F1} GB  (42%)", row.ValueText);
        Assert.Equal(42, gpu.History.Last());
        foreach (var style in new[] { "CompactH", "CompactV" })
        {
            widget.SetLayout(style);
            Assert.Equal("42%", row.CompactValueText);
        }
        gpu.Apply(new ResourceSample(42));
        Assert.Equal("42%", row.ValueText);
    }

    [Fact]
    public void EachGpuUsesItsOwnWindowsMemoryCounterAndCapacity()
    {
        const long gb = 1L << 30;
        var rtx = new GpuAdapter(0x123c8, "RTX", 8979, 8 * gb, 48 * gb);
        var uhd = new GpuAdapter(0x11fd6, "UHD", 9003, gb / 8, 48 * gb);
        Assert.Equal(@"\GPU Adapter Memory(luid_0x00000000_0x000123C8_phys_0)\Dedicated Usage", rtx.CounterPath);
        Assert.Equal(@"\GPU Adapter Memory(luid_0x00000000_0x00011FD6_phys_0)\Shared Usage", uhd.CounterPath);
        Assert.Equal(new ResourceSample(55, 2, 8), rtx.Sample(55, 2 * gb));
        Assert.Equal(new ResourceSample(12, 3, 48), uhd.Sample(12, 3 * gb));
        Assert.Equal(new ResourceSample(55), rtx.Sample(55, null));
        Assert.Equal(new ResourceSample(12, 0, 48), uhd.Sample(12, 0));
        Assert.Equal(new ResourceSample(25), new GpuAdapter(7, "Test", 0, 0, 0).Sample(25, 1));
    }

    [Fact]
    public void NetworkRatesIgnoreCounterResetsAndReportBothDirections()
    {
        Assert.Null(NetworkTraffic.Rate(20, 10, 1));
        Assert.Null(NetworkTraffic.Rate(0, 10, 0));
        Assert.Equal(8, NetworkTraffic.Rate(100, 2100, 2));
        var net = new ResourceReading(ResourceKind.Network, "Eth01", "Ethernet");
        net.Apply(new ResourceSample(8, 2400));
        Assert.Contains("↓8Kbit/s", net.ValueText);
        Assert.Equal("↓1K ↑0.3M", net.CompactValueText);
    }

    [Theory]
    [InlineData(0, "0K")]
    [InlineData(14000, "14K")]
    [InlineData(99000, "99K")]
    [InlineData(99500, "0.1M")]
    [InlineData(100000, "0.1M")]
    [InlineData(1500000, "1.5M")]
    [InlineData(9950000, "10M")]
    [InlineData(12700000, "13M")]
    [InlineData(99000000, "99M")]
    [InlineData(99500000, "0.1G")]
    [InlineData(1500000000, "1.5G")]
    [InlineData(12500000000, "13G")]
    [InlineData(100000000000, ">99G")]
    public void CompactTrafficUsesAtMostTwoDigits(long bytesPerSecond, string expected)
    {
        var net = new ResourceReading(ResourceKind.Network, "Eth01", "Ethernet");
        net.Apply(new(NetworkTraffic.Rate(0, bytesPerSecond, 1), null));
        Assert.Equal($"↓{expected} ↑—", net.CompactValueText);
    }

    [Fact]
    public void BothCompactLayoutsKeepTheSameWidthWhenNetworkUnitsChange()
    {
        var net = new ResourceReading(ResourceKind.Network, "Eth01", "Ethernet");
        using var widget = new WidgetViewModel([net]);
        widget.SetLayout("CompactVertical");
        var row = Assert.Single(widget.Rows);
        net.Apply(new(NetworkTraffic.Rate(0, 100000, 1), NetworkTraffic.Rate(0, 100000000, 1)));
        Assert.Equal("↓0.1M ↑0.1G", row.CompactValueText);
        Assert.Equal("↓0.0M ↑0.0M", row.CompactWidthSample);
        net.Apply(new(8000000, 0));
        Assert.Equal("↓1.0G ↑0K", row.CompactValueText);
        widget.SetLayout("CompactHorizontal");
        Assert.True(row.ShowGraph);
        Assert.Equal("↓0.0M ↑0.0M", row.CompactWidthSample);
        Assert.Equal("↓1.0G ↑0K", row.CompactValueText);
        widget.SetLayout("Full");
        Assert.Contains("Gbit/s", row.ValueText);
    }

    [Fact]
    public void GpuUsesBusiestEngineSummingProcessesOnlyOnThatEngine()
    {
        var gpu = new GpuLoad();
        gpu.Add("pid_1_luid_0x00000000_0x0000abcd_phys_0_eng_0_engtype_3D", 21);
        gpu.Add("pid_2_luid_0x00000000_0x0000abcd_phys_0_eng_0_engtype_3D", 30);
        gpu.Add("pid_2_luid_0x00000000_0x0000abcd_phys_0_eng_1_engtype_Copy", 33);
        Assert.Equal(51, gpu.Peak(0xabcd));
        Assert.Null(gpu.Peak(0xf00));
    }
}
