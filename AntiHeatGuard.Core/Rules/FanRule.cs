namespace SysTempControl;

/// <summary>
/// Правило усиления вентилятора: за каким датчиком следить и как реагировать.
/// Усиление включается только после непрерывного превышения порога в течение
/// <see cref="ArmSeconds"/> секунд и снимается через <see cref="ReleaseSeconds"/>
/// секунд после падения температуры ниже порога.
/// </summary>
public sealed class FanRule
{
    /// <summary>Id вентилятора (FanReading.Id), которым правило управляет.</summary>
    public string FanId { get; set; } = "";

    /// <summary>Id датчика температуры (SensorReading.Id), по которому срабатывает правило.</summary>
    public string SensorId { get; set; } = "";

    /// <summary>Порог включения усиления, °C.</summary>
    public float EnterTemp { get; set; } = 90;

    /// <summary>Температура, при которой вентилятор выходит на максимум, °C.</summary>
    public float FullSpeedTemp { get; set; } = 100;

    /// <summary>Сколько секунд температура должна непрерывно держаться ≥ порога, чтобы усиление включилось.</summary>
    public int ArmSeconds { get; set; } = 10;

    /// <summary>Сколько секунд падение температуры должно подтверждаться перед удержанием.</summary>
    public int DropConfirmSeconds { get; set; } = 5;

    /// <summary>Сколько секунд усиление держится после подтверждения падения температуры.</summary>
    public int ReleaseSeconds { get; set; } = 60;

    /// <summary>Длительность плавного повышения к температурной цели, секунд.</summary>
    public int RampUpSeconds { get; set; } = 10;

    /// <summary>Длительность плавного снижения к базовой скорости, секунд.</summary>
    public int RampDownSeconds { get; set; } = 10;

    /// <summary>Имя easing-функции; пустое или неизвестное значение — linear.</summary>
    public string EasingCurve { get; set; } = EasingFunctions.Linear;

    /// <summary>Нижняя ступень усиления (при температуре ровно на пороге), %.</summary>
    public float MinPercent { get; set; } = 60;

    /// <summary>Верхняя ступень усиления (при <see cref="FullSpeedTemp"/>), %.</summary>
    public float MaxPercent { get; set; } = 100;

    /// <summary>
    /// Нижний порог скорости в покое, %: пока температура ниже порога,
    /// вентилятор держит эту скорость. 0 — не управлять (заводской автомат).
    /// </summary>
    public float BaselinePercent { get; set; }

    public bool Enabled { get; set; } = true;

    internal FanRule Clone() => (FanRule)MemberwiseClone();
}
