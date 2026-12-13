namespace SysTempControl;

internal sealed record HardwareSection(string Title, IReadOnlyList<string> Items);

/// <summary>Готовое представление результатов безопасного обнаружения оборудования.</summary>
internal sealed class HardwareViewModel
{
    internal HardwareViewModel(IEnumerable<HardwareDevice> devices,
        IReadOnlyList<SensorReading> sensors, IReadOnlyList<FanReading> fans)
    {
        var hardware = devices.Distinct().ToArray();
        Summary = $"Безопасная проверка завершена: датчиков температур — {sensors.Count}, " +
            $"вентиляторов — {fans.Count}. При поиске выполняется только чтение, тестовая запись в контроллеры не производится.";
        Sections =
        [
            Section("Процессор", hardware, HardwareKind.Cpu),
            Section("Память", hardware, HardwareKind.Memory),
            Section("Видеокарты", hardware, HardwareKind.Gpu),
            Section("Жёсткие диски и SSD", hardware, HardwareKind.Storage),
            Section("Материнская плата", hardware, HardwareKind.Motherboard),
            new("Датчики температур", Items(sensors.Select(sensor => sensor.DisplayName))),
            new("Вентиляторы", Items(fans.Select(fan =>
                $"{fan.DisplayName} — {(fan.Controllable ? "управление доступно" : "только чтение оборотов")}")))
        ];
    }

    internal string Summary { get; }
    internal IReadOnlyList<HardwareSection> Sections { get; }

    private static HardwareSection Section(string title, IEnumerable<HardwareDevice> devices, HardwareKind kind) =>
        new(title, Items(devices.Where(device => device.Kind == kind).Select(device => device.Name)));

    private static IReadOnlyList<string> Items(IEnumerable<string> items)
    {
        var values = items.Where(value => !string.IsNullOrWhiteSpace(value)).Distinct().ToArray();
        return values.Length > 0 ? values : ["Не обнаружено"];
    }
}
