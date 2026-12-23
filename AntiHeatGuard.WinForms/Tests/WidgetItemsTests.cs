namespace SysTempControl.Tests;

public sealed class WidgetItemsTests
{
    [Fact]
    public void FanCanMoveAheadOfTemperatureInEveryLayoutWithoutLosingValues()
    {
        var cpu = SettingsTests.Reading("same");
        var fan = new FanReading { Id = "same", ShortName = "F1", DisplayName = "Fan" };
        IDisplayRow[] sources = [cpu, fan];
        var settings = new AppSettings();
        var editor = new WidgetItems(sources, settings.TemperatureOrder);
        using var widget = new WidgetViewModel(sources);
        var fanRow = widget.Rows[1];
        Assert.False(editor.Move(editor.Items[0], -1));
        Assert.True(editor.Move(editor.Items[1], -1));
        Assert.False(editor.Items[0].CanMoveUp);
        Assert.False(editor.Items[1].CanMoveDown);
        widget.SetOrder(settings.TemperatureOrder);
        foreach (var style in new[] { "CompactH", "CompactV", "Full" })
        {
            widget.SetLayout(style);
            Assert.Same(fanRow, widget.Rows[0]);
            fan.Enabled = false;
            Assert.Same(cpu, Assert.Single(widget.Rows).Source);
            fan.Enabled = true;
            Assert.Same(fanRow, widget.Rows[0]);
        }
        widget.ReplaceSources([cpu, fan]);
        Assert.Same(fan, widget.Rows[0].Source);
        widget.SetOrder([]);
        Assert.Same(cpu, widget.Rows[0].Source);
        Assert.Empty(settings.ResourceOrder);
    }

    [Fact]
    public void HiddenResourcesKeepTheirPlaceAndHistoryEvenWhenAllAreHidden()
    {
        var cpu = new ResourceReading(ResourceKind.Cpu, "CPU", "CPU");
        var ram = new ResourceReading(ResourceKind.Memory, "RAM", "RAM");
        var settings = new AppSettings();
        var editor = new WidgetItems([cpu, ram], settings.ResourceOrder);
        using var widget = new WidgetViewModel([cpu, ram]);
        settings.SetResourceEnabled(ram, false);
        Assert.Same(cpu, Assert.Single(widget.Rows).Source);
        settings.SetResourceEnabled(cpu, false);
        Assert.Empty(widget.Rows);
        ram.Apply(new ResourceSample(67));
        Assert.True(editor.Move(editor.Items[1], -1));
        widget.SetOrder(settings.ResourceOrder);
        settings.SetResourceEnabled(cpu, true);
        settings.SetResourceEnabled(ram, true);
        Assert.Same(ram, widget.Rows[0].Source);
        Assert.Equal(67, ram.History.Last());
        Assert.Empty(settings.DisabledResourceIds);
    }

    [Fact]
    public async Task OrderAndVisibilitySurviveImportMissingDevicesAndAdapterRenaming()
    {
        var path = Path.GetTempFileName();
        try
        {
            var net = new ResourceReading(ResourceKind.Network, "Eth01", "LAN", id: "net:abc");
            var cpu = new ResourceReading(ResourceKind.Cpu, "CPU", "CPU");
            var original = new AppSettings { TemperatureOrder = ["fan:1"], ResourceOrder = [cpu.Id, "offline", net.Id] };
            original.SetResourceEnabled(net, false);
            var editor = new WidgetItems([cpu, net], original.ResourceOrder);
            Assert.True(editor.Move(editor.Items[1], -1));
            await SettingsTransfer.ExportAsync(original, path);
            var settings = new AppSettings();
            settings.CopyFrom(await SettingsTransfer.ImportAsync(path));
            Assert.Equal(["fan:1"], settings.TemperatureOrder);
            Assert.Equal([net.Id, "offline", cpu.Id], settings.ResourceOrder);
            var renamed = new ResourceReading(ResourceKind.Network, "Eth02", "LAN 2", id: "net:abc");
            var other = new ResourceReading(ResourceKind.Network, "Eth01", "LAN", id: "net:other");
            settings.ApplyToResources([renamed, other]);
            Assert.False(renamed.Enabled);
            Assert.True(other.Enabled);
            var ordered = new WidgetItems([other, cpu, renamed], settings.ResourceOrder);
            Assert.Equal([renamed, cpu, other], ordered.Items.Select(i => i.Source));
            settings.CopyFrom(new AppSettings());
            settings.ApplyToResources([renamed]);
            Assert.True(renamed.Enabled);
            Assert.Empty(settings.ResourceOrder);
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void InvalidOrLegacySettingsPreserveDefaultOrder()
    {
        var settings = new AppSettings { ResourceOrder = [null!, "", "cpu", "cpu"], DisabledResourceIds = null!, TemperatureOrder = null! };
        SettingsNormalization.Apply(settings);
        Assert.Equal(["cpu"], settings.ResourceOrder);
        Assert.Empty(settings.DisabledResourceIds);
        Assert.Empty(settings.TemperatureOrder);
    }
}
