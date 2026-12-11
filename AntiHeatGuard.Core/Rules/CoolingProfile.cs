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

    /// <summary>Подтверждение устойчивого падения температуры перед удержанием, секунд.</summary>
    public int DropConfirmSeconds { get; set; } = 5;

    /// <summary>Удержание текущей скорости после подтверждения падения, секунд.</summary>
    public int ReleaseSeconds { get; set; }

    /// <summary>Длительность плавного повышения к температурной цели, секунд.</summary>
    public int RampUpSeconds { get; set; } = 10;

    /// <summary>Длительность плавного снижения к базовой скорости, секунд.</summary>
    public int RampDownSeconds { get; set; } = 10;

    /// <summary>Имя easing-функции; по умолчанию linear.</summary>
    public string EasingCurve { get; set; } = EasingFunctions.Linear;

    /// <summary>Индивидуальные переключатели усиления для этого профиля.</summary>
    public bool CpuBoostEnabled { get; set; } = true;
    public bool GpuBoostEnabled { get; set; } = true;
}
