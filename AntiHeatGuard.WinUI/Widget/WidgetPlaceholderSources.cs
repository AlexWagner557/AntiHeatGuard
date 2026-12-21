using SysTempControl;

namespace AntiHeatGuard.WinUI;

/// <summary>Лёгкий каркас виджета до завершения обнаружения оборудования.</summary>
internal static class WidgetPlaceholderSources
{
    private static readonly float[] TemperatureThresholds = [40, 55, 70, 82, 95];

    internal static IDisplayRow[] Create() =>
    [
        Sensor("Int", "CPU", SensorGroup.Cpu),
        Sensor("Ram0", Loc.T("sensor.memory", 0), SensorGroup.Memory),
        Sensor("Ram2", Loc.T("sensor.memory", 2), SensorGroup.Memory),
        Sensor("GPU", "GPU Intel", SensorGroup.GpuDiscrete),
        Sensor("GPUm", "GPU 5070 M", SensorGroup.GpuDiscrete),
        Sensor("NVMe", "NVMe", SensorGroup.Storage),
        Fan(1),
        Fan(2)
    ];

    private static SensorReading Sensor(string name, string displayName, SensorGroup group) => new()
    {
        Id = $"placeholder-{name}",
        DisplayName = displayName,
        ShortName = name,
        Group = group,
        Thresholds = TemperatureThresholds
    };

    private static FanReading Fan(int number) => new()
    {
        Id = $"placeholder-fan-{number}",
        DisplayName = Loc.T("fan.name", number),
        ShortName = $"Fan{number}"
    };
}
