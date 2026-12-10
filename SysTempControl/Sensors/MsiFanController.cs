namespace SysTempControl;

/// <summary>
/// Контроллер вентиляторов через фирменный интерфейс MSI_ACPI (WMI).
/// Применение процента: плоская кривая (все ступени = процент) записывается
/// в таблицу вентилятора через Set_Fan, затем включается флаг пользовательской
/// кривой Set_AP(1). Отпускание снимает флаг — прошивка возвращается на свою кривую.
/// Все записи — read-modify-write: неизвестные байты возвращаются как были.
/// </summary>
internal sealed class MsiFanController(Action<string>? log)
{
    private const byte FlagSubFunction = 0x01;
    private const int FlagByte = 1;
    private const byte CustomCurveFlag = 0x80;

    /// <summary>
    /// Задаёт постоянный процент скорости вентилятора (плоская кривая) и
    /// передаёт управление пользовательской таблице.
    /// </summary>
    internal bool ApplyPercent(int fanNumber, int percent, out string error)
    {
        var clamped = Math.Clamp(percent, 0, 100);
        var table = MsiAcpiWmi.Invoke("Get_Fan", MsiAcpiWmi.Request((byte)fanNumber), out error);
        if (table is null || table[0] != 0x01)
        {
            error = table is null ? error : $"Get_Fan({fanNumber}): статус 0x{table[0]:X2}";
            return false;
        }

        // Байт 8 (ceiling) и дальше — возвращаем как прочитали, меняем только ступени.
        var payload = (byte[])table.Clone();
        payload[0] = (byte)fanNumber;
        for (var duty = 1; duty <= 7; duty++)
            payload[duty] = (byte)clamped;

        if (!TryWrite("Set_Fan", payload, out error)) return false;
        return TrySetFlag(true, out error);
    }

    /// <summary>Возвращает управление вентиляторами прошивке (снимает флаг кривой).</summary>
    internal bool Release(out string error) => TrySetFlag(false, out error);

    private bool TrySetFlag(bool enabled, out string error)
    {
        var flag = MsiAcpiWmi.Invoke("Get_AP", MsiAcpiWmi.Request(FlagSubFunction), out error);
        if (flag is null) return false;

        var payload = (byte[])flag.Clone();
        payload[0] = FlagSubFunction;
        payload[FlagByte] = enabled
            ? (byte)(payload[FlagByte] | CustomCurveFlag)
            : (byte)(payload[FlagByte] & ~CustomCurveFlag);

        if (!TryWrite("Set_AP", payload, out error)) return false;

        var after = MsiAcpiWmi.Invoke("Get_AP", MsiAcpiWmi.Request(FlagSubFunction), out error);
        if (after is null) return false;

        var actual = (after[FlagByte] & CustomCurveFlag) != 0;
        if (actual == enabled) return true;

        error = $"Флаг кривой не подтвердился: просили {(enabled ? "вкл" : "выкл")}, читаем {(actual ? "вкл" : "выкл")}";
        log?.Invoke($"MSI контроллер: {error}");
        return false;
    }

    private static bool TryWrite(string method, byte[] payload, out string error)
    {
        var response = MsiAcpiWmi.Invoke(method, payload, out error);
        if (response is null) return false;
        if (response[0] == 0x01) return true;

        error = $"{method}: прошивка ответила ошибкой 0x{response[0]:X2}";
        return false;
    }
}
