namespace SysTempControl;

public sealed record HardwareSection(string Title, IReadOnlyList<string> Items);

/// <summary>Готовое представление результатов безопасного обнаружения оборудования.</summary>
public sealed class HardwareViewModel
{
    internal HardwareViewModel(IEnumerable<HardwareDevice> devices,
        IReadOnlyList<SensorReading> sensors, IReadOnlyList<FanReading> fans,
        Strings? strings = null)
    {
        strings ??= Strings.Load(Strings.DefaultCode);
        var hardware = devices.Distinct().ToArray();
        var windows = WindowsVersionInfo.Read();
        Summary = strings.T("hardware.summary", sensors.Count, fans.Count);
        Sections =
        [
            new(strings.T("hardware.windows"), [string.Join(" • ", new[]
            {
                windows.ProductName,
                windows.DisplayVersion,
                strings.T("hardware.windowsBuild", windows.Build)
            }.Where(value => !string.IsNullOrWhiteSpace(value)))]),
            Section(strings.T("hardware.cpu"), hardware, HardwareKind.Cpu, strings),
            Section(strings.T("hardware.memory"), hardware, HardwareKind.Memory, strings),
            Section(strings.T("hardware.gpu"), hardware, HardwareKind.Gpu, strings),
            Section(strings.T("hardware.storage"), hardware, HardwareKind.Storage, strings),
            Section(strings.T("hardware.motherboard"), hardware, HardwareKind.Motherboard, strings),
            new(strings.T("hardware.sensors"), Items(sensors.Select(sensor => sensor.DisplayName), strings)),
            new(strings.T("menu.fans"), Items(fans.Select(fan =>
                $"{fan.DisplayName} — {strings.T(fan.Controllable ? "hardware.controllable" : "hardware.readOnly")}"), strings))
        ];
    }

    public string Summary { get; }
    public IReadOnlyList<HardwareSection> Sections { get; }

    private static HardwareSection Section(string title, IEnumerable<HardwareDevice> devices,
        HardwareKind kind, Strings strings) =>
        new(title, Items(devices.Where(device => device.Kind == kind).Select(device => device.Name), strings));

    private static IReadOnlyList<string> Items(IEnumerable<string> items, Strings strings)
    {
        var values = items.Where(value => !string.IsNullOrWhiteSpace(value)).Distinct().ToArray();
        return values.Length > 0 ? values : [strings.T("hardware.notFound")];
    }
}
