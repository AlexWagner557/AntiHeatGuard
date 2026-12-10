namespace SysTempControl;

public enum SensorGroup
{
    Cpu,
    GpuDiscrete,
    Memory,
    Storage
}

/// <summary>Метаданные датчика и его показание в текущем кадре интерфейса.</summary>
public sealed class SensorReading : IDisplayRow
{
    public required string Id { get; init; }
    internal string? LegacyId { get; init; }
    public required string DisplayName { get; init; }
    public required string ShortName { get; init; }
    public required SensorGroup Group { get; init; }

    /// <summary>Пять опорных точек градиента от голубого до красного.</summary>
    public required float[] Thresholds { get; init; }

    public float? Temperature { get; set; }
    public bool Enabled { get; set; } = true;

    public string TemperatureText => Temperature is { } value ? $"{value:F1} °C" : "—";

    float? IDisplayRow.Value => Temperature;
    string IDisplayRow.ValueText => TemperatureText;
    string IDisplayRow.CompactValueText => Temperature is { } value ? $"{value:F1} C" : "—";
    string IDisplayRow.IconLabel => Temperature is { } value && float.IsFinite(value)
        ? ((int)MathF.Round(value)).ToString()
        : "--";
}
