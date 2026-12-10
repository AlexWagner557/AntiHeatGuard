namespace SysTempControl;

/// <summary>
/// Именованный набор параметров охлаждения: пороги и таймеры, применяемые
/// ко всем правилам вентиляторов разом. Активный профиль выбирается в меню.
/// </summary>
public sealed class CoolingProfile
{
    public string Name { get; set; } = "";

    /// <summary>Порог включения усиления, °C.</summary>
    public float EnterTemp { get; set; }

    /// <summary>Температура выхода на максимум, °C.</summary>
    public float FullSpeedTemp { get; set; }

    /// <summary>Нижняя ступень усиления (на пороге), %.</summary>
    public float MinPercent { get; set; }

    /// <summary>Верхняя ступень усиления (на максимуме), %.</summary>
    public float MaxPercent { get; set; }

    /// <summary>
    /// Нижний порог скорости в покое, %: пока температура ниже порога,
    /// вентилятор держит эту скорость. 0 — не управлять (заводской автомат).
    /// </summary>
    public float BaselinePercent { get; set; }

    /// <summary>Задержка включения: сколько секунд температура держится ≥ порога (0 — сразу).</summary>
    public int ArmSeconds { get; set; }

    /// <summary>Удержание усиления после падения температуры ниже порога, секунд.</summary>
    public int ReleaseSeconds { get; set; }
}
