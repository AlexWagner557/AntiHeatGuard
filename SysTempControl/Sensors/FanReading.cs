namespace SysTempControl;

/// <summary>Метаданные вентилятора и его показание в текущем кадре интерфейса.</summary>
public sealed class FanReading : IDisplayRow
{
    /// <summary>Опорные точки градиента цвета по оборотам: от тихой работы до максимума.</summary>
    private static readonly float[] RpmThresholds = [2000, 3000, 4000, 5000, 6000];

    public required string Id { get; init; }
    public required string DisplayName { get; init; }
    public required string ShortName { get; init; }

    /// <summary>Доступно ли программное управление скоростью этого вентилятора.</summary>
    public bool Controllable { get; init; }

    /// <summary>Обороты в минуту; null, если датчик недоступен в этом кадре.</summary>
    public float? Rpm { get; set; }

    /// <summary>Текущий заданный процент скорости при программном управлении.</summary>
    public float? Percent { get; set; }

    public bool Enabled { get; set; } = true;

    public string RpmText => Rpm is { } value ? $"{value:F0} RPM" : "—";

    float[] IDisplayRow.Thresholds => RpmThresholds;
    float? IDisplayRow.Value => Rpm;

    string IDisplayRow.ValueText => (Rpm, Percent) switch
    {
        ({ } rpm, { } percent) => $"{rpm:F0} RPM · {percent:F0}%",
        _ => RpmText
    };

    string IDisplayRow.CompactValueText => Rpm is { } value ? $"{value:F0}" : "—";

    string IDisplayRow.IconLabel => (Rpm, Percent) switch
    {
        ({ } _, { } percent) => $"{percent:F0}",
        ({ } rpm, null) => $"{rpm / 100:F0}",
        _ => "--"
    };
}
