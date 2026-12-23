using System.ComponentModel;

namespace SysTempControl.Tests;

public sealed class WidgetViewModelTests
{
    [Fact]
    public void ValueUpdateKeepsRowsAndStructureIntact()
    {
        var sensor = SettingsTests.Reading("cpu");
        using var viewModel = new WidgetViewModel([sensor]);
        var row = Assert.Single(viewModel.Rows);
        var structureVersion = viewModel.StructureVersion;
        var propertyChanges = 0;
        row.PropertyChanged += (_, _) => propertyChanges++;

        sensor.Temperature = 67.5f;

        Assert.Same(row, Assert.Single(viewModel.Rows));
        Assert.Equal(structureVersion, viewModel.StructureVersion);
        Assert.Equal(((IDisplayRow)sensor).ValueText, row.ValueText);
        Assert.Equal("68", row.IconLabel);
        Assert.True(propertyChanges > 0);
    }

    [Fact]
    public void SelectionChangesOnlyStructureAndReusesCachedRows()
    {
        var sensor = SettingsTests.Reading("cpu");
        var fan = new FanReading { Id = "fan", DisplayName = "Fan 1", ShortName = "Fan1" };
        using var viewModel = new WidgetViewModel([sensor, fan]);
        var sensorRow = viewModel.Rows[0];
        var fanRow = viewModel.Rows[1];
        var initialVersion = viewModel.StructureVersion;

        sensor.Enabled = false;
        Assert.Same(fanRow, Assert.Single(viewModel.Rows));
        Assert.Equal(initialVersion + 1, viewModel.StructureVersion);

        sensor.Enabled = true;
        Assert.Equal(2, viewModel.Rows.Count);
        Assert.Same(sensorRow, viewModel.Rows[0]);
        Assert.Same(fanRow, viewModel.Rows[1]);
        Assert.Equal(initialVersion + 2, viewModel.StructureVersion);
    }

    [Fact]
    public void LayoutChangeDoesNotRecreateRows()
    {
        var first = SettingsTests.Reading("cpu");
        var second = SettingsTests.Reading("gpu");
        using var viewModel = new WidgetViewModel([first, second]);
        var rows = viewModel.Rows.ToArray();
        var structureVersion = viewModel.StructureVersion;

        viewModel.SetLayout("CompactHorizontal");

        Assert.True(viewModel.IsHorizontal);
        Assert.False(viewModel.IsVertical);
        Assert.Equal(rows, viewModel.Rows.ToArray());
        Assert.Equal(structureVersion, viewModel.StructureVersion);
        Assert.All(viewModel.Rows, row => Assert.True(row.IsCompact));
        Assert.False(viewModel.Rows[0].ShowSeparator);
        Assert.True(viewModel.Rows[1].ShowSeparator);
        Assert.All(viewModel.Rows, row => Assert.Equal(28, row.RowHeight));
    }

    [Fact]
    public void HorizontalWidthsAreIndependentOfRpmAndTemperature()
    {
        var fan = new FanReading { Id = "fan", DisplayName = "Fan", ShortName = "Fan1" };
        var cpu = SettingsTests.Reading("cpu");
        using var widget = new WidgetViewModel([fan, cpu]);
        widget.SetLayout("CompactH");
        var fanRow = widget.Rows[0];
        var cpuRow = widget.Rows[1];
        Assert.Equal("00000", fanRow.CompactWidthSample);
        Assert.Equal("000,0 C", cpuRow.CompactWidthSample);
        var changes = new List<string?>();
        foreach (var row in widget.Rows)
            row.PropertyChanged += (_, args) => changes.Add(args.PropertyName);
        foreach (var rpm in new float?[] { 0, 999, 1111, 1888, 6234, 10000, null })
        {
            fan.Rpm = rpm;
            cpu.Temperature = rpm is null ? null : rpm >= 1888 ? 100.1f : 9.9f;
            Assert.Equal(((IDisplayRow)fan).CompactValueText, fanRow.CompactValueText);
            Assert.Equal(((IDisplayRow)cpu).CompactValueText, cpuRow.CompactValueText);
        }
        Assert.Contains(nameof(WidgetRowViewModel.CompactValueText), changes);
        Assert.DoesNotContain(nameof(WidgetRowViewModel.CompactWidthSample), changes);
        widget.SetLayout("CompactV");
        Assert.All(widget.Rows, row => Assert.Empty(row.CompactWidthSample));
    }

    [Fact]
    public void SourceReplacementKeepsLayoutAndStopsOldSubscriptions()
    {
        var placeholder = SettingsTests.Reading("placeholder");
        using var viewModel = new WidgetViewModel([placeholder]);
        viewModel.SetLayout("CompactHorizontal");
        var real = SettingsTests.Reading("cpu");
        real.Temperature = 71.5f;

        viewModel.ReplaceSources([real]);

        var row = Assert.Single(viewModel.Rows);
        Assert.Same(real, row.Source);
        Assert.Equal("71,5 C", row.CompactValueText);
        Assert.True(row.IsCompact);
        var oldStructureVersion = viewModel.StructureVersion;
        placeholder.Enabled = false;
        Assert.Equal(oldStructureVersion, viewModel.StructureVersion);
        real.Temperature = 72.5f;
        Assert.Equal("72,5 C", row.CompactValueText);
    }

    [Fact]
    public void DerivedReadingNotificationsRefreshRowOnlyOnce()
    {
        var source = new CountingRow();
        using var viewModel = new WidgetViewModel([source]);
        source.ResetValueTextReads();

        source.PublishValue();

        Assert.Equal(1, source.ValueTextReads);
    }

    [Fact]
    public void ColorScalePreservesEndpointsAndRejectsUnknownValues()
    {
        var thresholds = new[] { 40f, 55f, 70f, 82f, 95f };
        Assert.Equal(new DisplayColor(41, 182, 246), DisplayColorScale.ForValue(40, thresholds));
        Assert.Equal(new DisplayColor(239, 83, 80), DisplayColorScale.ForValue(95, thresholds));
        Assert.Equal(new DisplayColor(117, 117, 117), DisplayColorScale.ForValue(null, thresholds));
        Assert.Equal(new DisplayColor(117, 117, 117), DisplayColorScale.ForValue(float.NaN, thresholds));
    }

    private sealed class CountingRow : ObservableObject, IDisplayRow
    {
        internal int ValueTextReads { get; private set; }
        public string DisplayName => "CPU";
        public string ShortName => "CPU";
        public bool Enabled { get; set; } = true;
        public float? Value => 52.5f;
        public float[] Thresholds => [40, 55, 70, 82, 95];
        public string CompactValueText => "52,5 C";
        public string IconLabel => "53";

        public string ValueText
        {
            get
            {
                ValueTextReads++;
                return "52,5 °C";
            }
        }

        internal void ResetValueTextReads() => ValueTextReads = 0;

        internal void PublishValue()
        {
            OnPropertyChanged(nameof(IDisplayRow.Value));
            OnPropertyChanged(nameof(IDisplayRow.ValueText));
            OnPropertyChanged(nameof(IDisplayRow.CompactValueText));
            OnPropertyChanged(nameof(IDisplayRow.IconLabel));
        }
    }
}
