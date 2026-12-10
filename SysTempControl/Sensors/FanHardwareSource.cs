using LibreHardwareMonitor.Hardware;

namespace SysTempControl;

/// <summary>
/// Источник показаний вентиляторов: обнаруживает датчики оборотов через LibreHardwareMonitor
/// и, где возможно, программные контролы скорости. На ноутбуках с закрытым EC
/// список может оказаться пустым — это штатная ситуация, не ошибка.
/// </summary>
internal sealed class FanHardwareSource : IDisposable
{
    private readonly Computer _computer = new()
    {
        IsCpuEnabled = true,
        IsGpuEnabled = true,
        IsMotherboardEnabled = true,
        IsControllerEnabled = true
    };

    private readonly List<FanBinding> _bindings = [];

    internal IReadOnlyList<FanReading> Readings { get; }

    internal FanHardwareSource()
    {
        try
        {
            _computer.Open();
            foreach (var hardware in _computer.Hardware)
            {
                UpdateTree(hardware);
                Discover(hardware);
            }

            Readings = _bindings.Select(binding => binding.Reading).ToArray();
        }
        catch
        {
            _computer.Close();
            throw;
        }
    }

    internal void ReadRpms(Span<float?> rpms)
    {
        if (_bindings.Count == 0) return;
        foreach (var hardware in _computer.Hardware)
            UpdateTree(hardware);

        for (var index = 0; index < _bindings.Count; index++)
            rpms[index] = _bindings[index].Sensor.Value;
    }

    /// <summary>Задаёт программный процент скорости; false, если контрола нет или вызов не удался.</summary>
    internal bool TrySetPercent(FanReading reading, float percent)
    {
        foreach (var binding in _bindings)
        {
            if (!ReferenceEquals(binding.Reading, reading) || binding.Control is null) continue;
            try
            {
                binding.Control.SetSoftware(percent);
                return true;
            }
            catch
            {
                return false;
            }
        }
        return false;
    }

    /// <summary>Возвращает вентилятору заводское управление; false, если контрола нет.</summary>
    internal bool RestoreDefault(FanReading reading)
    {
        foreach (var binding in _bindings)
        {
            if (!ReferenceEquals(binding.Reading, reading) || binding.Control is null) continue;
            try { binding.Control.SetDefault(); return true; }
            catch { return false; }
        }
        return false;
    }

    /// <summary>Возвращает всем вентиляторам заводское управление. Вызывается при выходе.</summary>
    internal void RestoreDefaults()
    {
        foreach (var binding in _bindings)
        {
            if (binding.Control is null) continue;
            try { binding.Control.SetDefault(); }
            catch { /* EC мог уже забрать управление — некритично. */ }
        }
    }

    private void Discover(IHardware hardware)
    {
        foreach (var sensor in hardware.Sensors)
        {
            if (sensor.SensorType != SensorType.Fan) continue;
            _bindings.Add(new FanBinding(new FanReading
            {
                Id = $"fan:{hardware.Identifier}:{sensor.Identifier}",
                DisplayName = sensor.Name,
                ShortName = $"Fan{_bindings.Count}",
                Controllable = sensor.Control is not null
            }, sensor));
        }

        foreach (var child in hardware.SubHardware)
            Discover(child);
    }

    private static void UpdateTree(IHardware hardware)
    {
        hardware.Update();
        foreach (var child in hardware.SubHardware)
            UpdateTree(child);
    }

    public void Dispose() => _computer.Close();

    private sealed record FanBinding(FanReading Reading, ISensor Sensor)
    {
        internal IControl? Control => Sensor.Control;
    }
}
