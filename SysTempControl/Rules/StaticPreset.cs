namespace SysTempControl;

/// <summary>
/// Статический пресет скорости: фиксированный процент для каждого вентилятора,
/// который держится постоянно — без автоматики по температуре.
/// Пока пресет активен, правила усиления для вентиляторов не действуют.
/// </summary>
public sealed class StaticPreset
{
    public string Name { get; set; } = "";

    /// <summary>Процент, которым заполняются вентиляторы без явного значения.</summary>
    public float DefaultPercent { get; set; }

    /// <summary>Скорость каждого вентилятора: FanId → процент.</summary>
    public Dictionary<string, float> PerFan { get; set; } = new();
}
