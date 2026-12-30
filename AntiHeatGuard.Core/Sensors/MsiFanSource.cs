namespace SysTempControl;

/// <summary>
/// Источник оборотов вентиляторов через фирменный интерфейс MSI_ACPI (WMI).
/// Вентилятор считается существующим, если его таблица кривой непустая
/// (Get_Fan(n) со статусом 0x01); обороты читаются из тахометров Get_Fan(0).
/// На машинах без интерфейса конструктор мягко возвращает пустой список.
/// </summary>
internal sealed class MsiFanSource
{
    private const int MaxFans = 4;
    private readonly MsiAcpiWmi _wmi;

    private readonly (FanReading Reading, int FanNumber)[] _bindings;

    internal IReadOnlyList<FanReading> Readings { get; }

    internal MsiFanSource(MsiAcpiWmi wmi, Action<string>? log, string nameTemplate = "Вентилятор {0}")
    {
        _wmi = wmi;
        var bindings = new List<(FanReading, int)>();
        for (var fan = 1; fan <= MaxFans; fan++)
        {
            var table = _wmi.Invoke("Get_Fan", MsiAcpiWmi.Request((byte)fan), out var error);
            if (table is null)
            {
                log?.Invoke($"MSI WMI: Get_Fan({fan}): {error}");
                break;
            }
            if (table[0] != 0x01) continue;

            bindings.Add((new FanReading
            {
                Id = $"msi-fan:{fan}",
                Number = fan,
                DisplayName = string.Format(nameTemplate, fan),
                ShortName = $"Fan{fan}",
                Controllable = true
            }, fan));
        }

        _bindings = bindings.ToArray();
        Readings = Array.AsReadOnly(_bindings.Select(binding => binding.Reading).ToArray());
    }

    /// <summary>Обновляет обороты всех обнаруженных вентиляторов одним вызовом тахометров.</summary>
    internal void ReadRpms(Span<float?> rpms)
    {
        if (_bindings.Length == 0) return;
        var tacho = _wmi.Invoke("Get_Fan", MsiAcpiWmi.Request(0), out _);
        for (var index = 0; index < _bindings.Length; index++)
        {
            rpms[index] = tacho is null
                ? null
                : RpmFromRaw(ReadTacho(tacho, _bindings[index].FanNumber - 1));
        }
    }

    /// <summary>Номер вентилятора (1..4) для передачи в контроллер.</summary>
    internal int FanNumberOf(FanReading reading)
    {
        foreach (var binding in _bindings)
            if (ReferenceEquals(binding.Reading, reading))
                return binding.FanNumber;
        return -1;
    }

    private static ushort ReadTacho(byte[] tacho, int index) =>
        (ushort)((tacho[1 + index * 2] << 8) | tacho[2 + index * 2]);

    private static float RpmFromRaw(ushort raw) => raw == 0 ? 0 : 480000f / raw;
}
