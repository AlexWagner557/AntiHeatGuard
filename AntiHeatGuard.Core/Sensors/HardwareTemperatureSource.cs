using System.Text.RegularExpressions;
using LibreHardwareMonitor.Hardware;

namespace SysTempControl;

internal sealed class HardwareTemperatureSource : IDisposable
{
    private static readonly float[] CpuThresholds = [40, 55, 70, 82, 95];
    private static readonly float[] GpuThresholds = [35, 50, 65, 78, 90];
    private static readonly float[] GpuMemoryThresholds = [40, 55, 70, 85, 100];
    private static readonly float[] RamThresholds = [35, 45, 55, 70, 85];
    private static readonly Regex GpuModel = new(@"\b(?:RTX|GTX|RX)\s*(\d{3,5})\b", RegexOptions.IgnoreCase);

    private readonly Computer _computer = new()
    {
        IsCpuEnabled = true,
        IsGpuEnabled = true,
        IsMemoryEnabled = true,
        IsMotherboardEnabled = true
    };

    private readonly List<(SensorReading Reading, ISensor Sensor)> _bindings = [];
    private readonly IHardware[] _pollDevices;

    internal IReadOnlyList<SensorReading> Readings { get; }
    internal IReadOnlyList<HardwareDevice> Devices { get; }

    internal HardwareTemperatureSource()
    {
        try
        {
            _computer.Open();
            var devices = new List<HardwareDevice>();
            foreach (var hardware in _computer.Hardware)
            {
                HardwarePolling.InitializeTree(hardware);
                Discover(hardware);
                DiscoverDevices(hardware, devices);
            }

            _pollDevices = HardwarePolling.ForSensors(_bindings.Select(binding => binding.Sensor));
            Readings = _bindings.Select(binding => binding.Reading).ToArray();
            Devices = devices.Distinct().ToArray();
        }
        catch
        {
            _computer.Close();
            throw;
        }
    }

    internal void ReadTemperatures(Span<float?> temperatures)
    {
        foreach (var hardware in _pollDevices)
            hardware.Update();

        for (var index = 0; index < _bindings.Count; index++)
            temperatures[index] = _bindings[index].Sensor.Value;
    }

    private void Discover(IHardware hardware)
    {
        var temperatures = hardware.Sensors.Where(sensor => sensor.SensorType == SensorType.Temperature).ToArray();
        switch (hardware.HardwareType)
        {
            case HardwareType.Cpu:
                DiscoverCpu(hardware, temperatures);
                break;
            case HardwareType.GpuNvidia or HardwareType.GpuAmd:
                DiscoverGpu(hardware, temperatures);
                break;
            case HardwareType.Memory:
                foreach (var sensor in temperatures.Where(sensor => sensor.Name.StartsWith("DIMM")))
                    AddMemory(hardware, sensor);
                break;
        }
    }

    private void DiscoverCpu(IHardware hardware, ISensor[] temperatures)
    {
        var sensor = temperatures.FirstOrDefault(sensor => sensor.Name == "CPU Package")
            ?? temperatures.FirstOrDefault(sensor => sensor.Name == "Core Max");
        if (sensor is not null)
        {
            Bind(sensor, new SensorReading
            {
                Id = $"cpu:{hardware.Identifier}",
                LegacyId = "cpu",
                DisplayName = "CPU + GPU Intel",
                ShortName = "Int",
                Group = SensorGroup.Cpu,
                Thresholds = CpuThresholds
            });
        }
    }

    private void DiscoverGpu(IHardware hardware, ISensor[] temperatures)
    {
        var match = GpuModel.Match(hardware.Name);
        var name = match.Success ? $"GPU {match.Groups[1].Value}" : "GPU";
        if (temperatures.FirstOrDefault(sensor => sensor.Name == "GPU Core") is { } core)
            Bind(core, GpuReading(hardware, name, memory: false));

        if (temperatures.FirstOrDefault(sensor => sensor.Name.Contains("Memory Junction")) is { } memory)
            Bind(memory, GpuReading(hardware, name, memory: true));
    }

    private static SensorReading GpuReading(IHardware hardware, string name, bool memory)
    {
        var legacyId = memory ? "gpu-mem" : "gpu-core";
        return new()
        {
            Id = $"{legacyId}:{hardware.Identifier}",
            LegacyId = legacyId,
            DisplayName = memory ? $"{name} M" : name,
            ShortName = memory ? "GPUm" : "GPU",
            Group = SensorGroup.GpuDiscrete,
            Thresholds = memory ? GpuMemoryThresholds : GpuThresholds
        };
    }

    private void AddMemory(IHardware hardware, ISensor sensor)
    {
        Bind(sensor, new SensorReading
        {
            Id = $"ram:{hardware.Identifier}:{sensor.Identifier}",
            LegacyId = $"ram-{sensor.Name}",
            DisplayName = $"RAM {sensor.Name}",
            ShortName = "Ram" + sensor.Name.Split('#').Last().Trim(),
            Group = SensorGroup.Memory,
            Thresholds = RamThresholds
        });
    }

    private static void DiscoverDevices(IHardware hardware, List<HardwareDevice> devices)
    {
        HardwareKind? kind = hardware.HardwareType switch
        {
            HardwareType.Cpu => HardwareKind.Cpu,
            HardwareType.GpuNvidia or HardwareType.GpuAmd or HardwareType.GpuIntel => HardwareKind.Gpu,
            HardwareType.Memory when hardware.Name is not "Total Memory" and not "Virtual Memory" => HardwareKind.Memory,
            HardwareType.Motherboard => HardwareKind.Motherboard,
            _ => null
        };
        if (kind is not null && !string.IsNullOrWhiteSpace(hardware.Name))
            devices.Add(new HardwareDevice(kind.Value, hardware.Name.Trim()));
        foreach (var child in hardware.SubHardware) DiscoverDevices(child, devices);
    }

    private void Bind(ISensor sensor, SensorReading reading) => _bindings.Add((reading, sensor));

    public void Dispose() => _computer.Close();
}

/// <summary>Инициализация LibreHardwareMonitor и порядок обновления реально используемых устройств.</summary>
internal static class HardwarePolling
{
    internal static void InitializeTree(IHardware hardware)
    {
        // Некоторые сенсоры активируются только при очередном Update. Из LHM нужен только Value.
        hardware.SensorAdded += DisableHistory;
        hardware.Update();
        foreach (var sensor in hardware.Sensors) DisableHistory(sensor);
        foreach (var child in hardware.SubHardware) InitializeTree(child);
    }

    private static void DisableHistory(ISensor sensor) => sensor.ValuesTimeWindow = TimeSpan.Zero;

    internal static IHardware[] ForSensors(IEnumerable<ISensor> sensors)
    {
        var devices = new List<IHardware>();
        foreach (var sensor in sensors) Include(sensor.Hardware);
        return devices.ToArray();

        // Родитель обновляется до дочернего устройства, даже если собственных показаний у него нет.
        void Include(IHardware device)
        {
            if (devices.Contains(device)) return;
            if (device.Parent is { } parent) Include(parent);
            devices.Add(device);
        }
    }
}
