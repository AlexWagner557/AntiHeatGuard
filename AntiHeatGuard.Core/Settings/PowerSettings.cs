namespace SysTempControl;

/// <summary>
/// Настройки питания: таймер выключения ПК, режим бодрствования
/// и защита от перегрева. Переживают перезапуск приложения.
/// </summary>
public sealed class PowerSettings
{
    internal void SetShutdownTimer(int minutes) =>
        ShutdownAt = minutes > 0 ? DateTime.Now.AddMinutes(minutes) : null;

    internal void SetKeepAwake(string mode)
    {
        KeepAwake = mode;
        KeepAwakeUntil = mode.StartsWith('M') && int.TryParse(mode[1..], out var minutes)
            ? DateTime.Now.AddMinutes(minutes) : null;
    }

    /// <summary>Когда выключить ПК; null — таймер не задан.</summary>
    public DateTime? ShutdownAt { get; set; }

    /// <summary>
    /// «Default» — стандартное поведение по схеме питания; «Indefinite» —
    /// не спать и не гасить экран бесконечно; «M30»/«M60»/«M120» — N минут.
    /// </summary>
    public string KeepAwake { get; set; } = "Default";

    /// <summary>До какого момента бодрствовать (для режимов M*).</summary>
    public DateTime? KeepAwakeUntil { get; set; }

    /// <summary>Принудительно выключать ПК при непрерывном перегреве.</summary>
    public bool OverheatProtection { get; set; }

    /// <summary>Порог перегрева любого датчика, °C.</summary>
    public float OverheatTemp { get; set; } = 100;

    /// <summary>Сколько секунд перегрев должен держаться непрерывно.</summary>
    public int OverheatSeconds { get; set; } = 300;
}
