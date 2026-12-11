using System.ComponentModel;

namespace SysTempControl.Tests;

public sealed class ObservableReadingTests
{
    [Fact]
    public void TemperatureNotifiesBindingsOnlyWhenValueChanges()
    {
        var reading = SettingsTests.Reading("cpu");
        var properties = new List<string?>();
        ((INotifyPropertyChanged)reading).PropertyChanged += (_, args) => properties.Add(args.PropertyName);

        reading.Temperature = 52.5f;
        reading.Temperature = 52.5f;

        Assert.Contains(nameof(SensorReading.Temperature), properties);
        Assert.Contains(nameof(SensorReading.TemperatureText), properties);
        Assert.Contains(nameof(IDisplayRow.ValueText), properties);
        Assert.Contains(nameof(IDisplayRow.CompactValueText), properties);
        Assert.Contains(nameof(IDisplayRow.IconLabel), properties);
        Assert.Equal(1, properties.Count(name => name == nameof(SensorReading.Temperature)));
    }

    [Fact]
    public void FanRpmAndPercentProduceCompleteDisplayUpdate()
    {
        var fan = new FanReading { Id = "fan", DisplayName = "Fan", ShortName = "F", Controllable = true };
        var properties = new List<string?>();
        ((INotifyPropertyChanged)fan).PropertyChanged += (_, args) => properties.Add(args.PropertyName);

        fan.Rpm = 3200;
        fan.Percent = 75;

        Assert.Equal("3200 RPM · 75%", ((IDisplayRow)fan).ValueText);
        Assert.Equal("75", ((IDisplayRow)fan).IconLabel);
        Assert.Contains(nameof(FanReading.RpmText), properties);
        Assert.Equal(2, properties.Count(name => name == nameof(IDisplayRow.ValueText)));
    }

    [Fact]
    public void FanSnapshotPublishesOneDisplayUpdateForRpmAndPercent()
    {
        var snapshots = new FanSnapshots(1);
        var fan = new FanReading { Id = "fan", DisplayName = "Fan", ShortName = "F" };
        var properties = new List<string?>();
        ((INotifyPropertyChanged)fan).PropertyChanged += (_, args) => properties.Add(args.PropertyName);
        snapshots.SamplingBuffer[0] = 4100;
        snapshots.SamplingPercentBuffer[0] = 80;
        snapshots.Publish();

        Assert.True(snapshots.ApplyTo([fan]));

        Assert.Equal(1, properties.Count(name => name == nameof(IDisplayRow.Value)));
        Assert.Equal(1, properties.Count(name => name == nameof(IDisplayRow.ValueText)));
        Assert.Equal(1, properties.Count(name => name == nameof(IDisplayRow.CompactValueText)));
        Assert.Equal(1, properties.Count(name => name == nameof(IDisplayRow.IconLabel)));
    }

    [Fact]
    public void FanSnapshotTransfersRpmAndPercentTogether()
    {
        var snapshots = new FanSnapshots(1);
        var fan = new FanReading { Id = "fan", DisplayName = "Fan", ShortName = "F" };
        snapshots.SamplingBuffer[0] = 4100;
        snapshots.SamplingPercentBuffer[0] = 80;

        Assert.True(snapshots.Publish());
        Assert.True(snapshots.ApplyTo([fan]));
        Assert.Equal(4100, fan.Rpm);
        Assert.Equal(80, fan.Percent);
        Assert.False(snapshots.Publish());
        Assert.False(snapshots.ApplyTo([fan]));

        snapshots.SamplingPercentBuffer[0] = null;
        Assert.True(snapshots.Publish());
        Assert.True(snapshots.ApplyTo([fan]));
        Assert.Equal(4100, fan.Rpm);
        Assert.Null(fan.Percent);
    }
}
