namespace SysTempControl;

/// <summary>Единая точка записи в аппаратные контроллеры вентиляторов.</summary>
internal interface IFanControlBackend
{
    int FanNumberOf(FanReading fan);
    bool TryApply(FanReading fan, int fanNumber, int percent, out string error);
    bool ReleaseMsi(out string error);

    // Для контроллеров с единым режимом нет отдельных таблиц для восстановления.
    bool ReleaseMsiCurve(int fanNumber, out string error)
    {
        error = "";
        return true;
    }

    bool ReleaseLhm(FanReading fan);
}

internal sealed class FanControlBackend(
    FanHardwareSource? lhm,
    MsiFanSource msi,
    MsiFanController msiController) : IFanControlBackend
{
    public int FanNumberOf(FanReading fan) => msi.FanNumberOf(fan);

    public bool TryApply(FanReading fan, int fanNumber, int percent, out string error)
    {
        if (fanNumber > 0) return msiController.ApplyPercent(fanNumber, percent, out error);
        error = lhm is null
            ? "источник LHM недоступен"
            : lhm.TrySetPercent(fan, percent) ? "" : "контрол недоступен";
        return error.Length == 0;
    }

    public bool ReleaseMsi(out string error) => msiController.Release(out error);

    public bool ReleaseMsiCurve(int fanNumber, out string error) =>
        msiController.ReleaseCurve(fanNumber, out error);

    public bool ReleaseLhm(FanReading fan) => lhm is not null && lhm.RestoreDefault(fan);
}
