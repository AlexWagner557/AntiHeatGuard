namespace SysTempControl;

/// <summary>
/// Контроллер вентиляторов через фирменный интерфейс MSI_ACPI (WMI).
/// Применение процента: плоская кривая (все ступени = процент) записывается
/// в таблицу вентилятора через Set_Fan, затем включается флаг пользовательской
/// кривой Set_AP(1). Возвращаем исходные кривые и снимаем только свой флаг.
/// Все записи — read-modify-write: неизвестные байты возвращаются как были.
/// </summary>
internal sealed class MsiFanController(MsiAcpiWmi wmi, Action<string>? log)
{
    private const byte FlagSubFunction = 0x01;
    private const int FlagByte = 1;
    private const byte CustomCurveFlag = 0x80;

    // Флаг общий для всех вентиляторов. Даже потерянный ответ не отменяет запись в EC.
    private bool _enabledByUs;
    private readonly Dictionary<int, SavedCurve> _curves = [];

    // При потере ответа контроллер мог как сохранить прежний процент, так и принять новый.
    private readonly record struct SavedCurve(byte[] Original, byte Requested, byte? Previous)
    {
        internal bool Matches(ReadOnlySpan<byte> steps) =>
            (steps[0] == Requested || steps[0] == Previous) && !steps.ContainsAnyExcept(steps[0]);
    }

    internal bool ApplyPercent(int fanNumber, int percent, out string error)
    {
        var table = ReadTable(fanNumber, out error);
        if (table is null) return false;

        var value = (byte)Math.Clamp(percent, 0, 100);
        var steps = table.AsSpan(1, 7);
        var ours = _curves.TryGetValue(fanNumber, out var saved) && saved.Matches(steps);
        var original = ours ? saved.Original : steps.ToArray();
        _curves[fanNumber] = new SavedCurve(original, value, ours ? steps[0] : null);
        table[0] = (byte)fanNumber;
        steps.Fill(value);
        if (!TryWrite("Set_Fan", table, out error)) return false;
        _curves[fanNumber] = new SavedCurve(original, value, null);

        // Читаем актуальные биты после Set_Fan, перед изменением общего флага.
        var flags = ReadFlags(out error);
        if (flags is null) return false;
        if ((flags[FlagByte] & CustomCurveFlag) != 0) return true;
        _enabledByUs = true;
        return SetFlag(flags, true, out error);
    }

    internal bool Release(out string error)
    {
        // Один недоступный вентилятор не должен препятствовать восстановлению остальных.
        bool restored;
        try { restored = ReleaseFlag(out error); }
        catch (Exception exception)
        {
            restored = false;
            error = exception.Message;
        }
        foreach (var fan in _curves.Keys.ToArray())
        {
            string failure;
            try
            {
                if (ReleaseCurve(fan, out failure)) continue;
            }
            catch (Exception exception) { failure = $"MSI {fan}: {exception.Message}"; }
            restored = false;
            error = string.IsNullOrEmpty(error) ? failure : $"{error}. {failure}";
        }
        return restored;
    }

    private bool ReleaseFlag(out string error)
    {
        error = "";
        if (!_enabledByUs) return true;
        var flags = ReadFlags(out error);
        if (flags is null) return false;
        if ((flags[FlagByte] & CustomCurveFlag) != 0 && !SetFlag(flags, false, out error)) return false;
        _enabledByUs = false;
        return true;
    }

    internal bool ReleaseCurve(int fan, out string error)
    {
        error = "";
        if (!_curves.TryGetValue(fan, out var saved)) return true;
        var table = ReadTable(fan, out error);
        if (table is null) return false;
        var steps = table.AsSpan(1, 7);

        // Пропускаем уже восстановленные и изменённые извне кривые.
        if (!steps.SequenceEqual(saved.Original) && saved.Matches(steps))
        {
            table[0] = (byte)fan;
            saved.Original.CopyTo(steps);
            if (!TryWrite("Set_Fan", table, out error)) return false;
            var after = ReadTable(fan, out error);
            if (after is null) return false;
            if (!after.AsSpan(1, 7).SequenceEqual(saved.Original))
            {
                error = $"Get_Fan({fan}): возврат кривой не подтверждён";
                return false;
            }
        }
        _curves.Remove(fan);
        return true;
    }

    private byte[]? ReadTable(int fan, out string error)
    {
        var table = wmi.Invoke("Get_Fan", MsiAcpiWmi.Request((byte)fan), out error);
        if (table is null || table[0] == 0x01) return table;
        error = $"Get_Fan({fan}): статус 0x{table[0]:X2}";
        return null;
    }

    private byte[]? ReadFlags(out string error) =>
        wmi.Invoke("Get_AP", MsiAcpiWmi.Request(FlagSubFunction), out error);

    private bool SetFlag(byte[] payload, bool enabled, out string error)
    {
        payload[0] = FlagSubFunction;
        payload[FlagByte] = enabled
            ? (byte)(payload[FlagByte] | CustomCurveFlag)
            : (byte)(payload[FlagByte] & ~CustomCurveFlag);

        if (!TryWrite("Set_AP", payload, out error)) return false;

        var after = ReadFlags(out error);
        if (after is null) return false;

        var actual = (after[FlagByte] & CustomCurveFlag) != 0;
        if (actual == enabled) return true;

        error = $"Флаг кривой не подтвердился: просили {(enabled ? "вкл" : "выкл")}, читаем {(actual ? "вкл" : "выкл")}";
        log?.Invoke($"MSI контроллер: {error}");
        return false;
    }

    private bool TryWrite(string method, byte[] payload, out string error)
    {
        var response = wmi.Invoke(method, payload, out error);
        if (response is null) return false;
        if (response[0] == 0x01) return true;

        error = $"{method}: прошивка ответила ошибкой 0x{response[0]:X2}";
        return false;
    }
}
