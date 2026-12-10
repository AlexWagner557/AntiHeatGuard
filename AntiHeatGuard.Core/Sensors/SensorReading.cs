namespace SysTempControl;

public enum SensorGroup
{
    Cpu,
    GpuDiscrete,
    Memory,
    Storage
}

/// <summary>Метаданные датчика и его показание в текущем кадре интерфейса.</summary>
public sealed class SensorReading : ObservableObject, IDisplayRow
{
    private float? _temperature;
    private bool _enabled = true;

    public required string Id { get; init; }
    internal string? LegacyId { get; init; }
    public required string DisplayName { get; init; }
    public required string ShortName { get; init; }
    public required SensorGroup Group { get; init; }

    /// <summary>Пять опорных точек градиента от голубого до красного.</summary>
    public required float[] Thresholds { get; init; }

    public float? Temperature
    {
        get => _temperature;
        set
        {
            if (!SetProperty(ref _temperature, value)) return;
            OnPropertyChanged(nameof(TemperatureText));
            OnPropertyChanged(nameof(IDisplayRow.Value));
            OnPropertyChanged(nameof(IDisplayRow.ValueText));
            OnPropertyChanged(nameof(IDisplayRow.CompactValueText));
            OnPropertyChanged(nameof(IDisplayRow.IconLabel));
        }
    }

    public bool Enabled
    {
        get => _enabled;
        set => SetProperty(ref _enabled, value);
    }

    public string TemperatureText => Temperature is { } value ? $"{value:F1} °C" : "—";

    float? IDisplayRow.Value => Temperature;
    string IDisplayRow.ValueText => TemperatureText;
    string IDisplayRow.CompactValueText => Temperature is { } value ? $"{value:F1} C" : "—";
    string IDisplayRow.IconLabel => Temperature is { } value && float.IsFinite(value)
        ? ((int)MathF.Round(value)).ToString()
        : "--";
}
