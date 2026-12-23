namespace SysTempControl;

/// <summary>Метаданные вентилятора и его показание в текущем кадре интерфейса.</summary>
public sealed class FanReading : ObservableObject, IDisplayRow
{
    /// <summary>Опорные точки градиента цвета по оборотам: от тихой работы до максимума.</summary>
    private static readonly float[] RpmThresholds = [2000, 3000, 4000, 5000, 6000];

    private float? _rpm;
    private float? _percent;
    private bool _enabled = true;

    public required string Id { get; init; }
    private string _displayName = "";
    public required string DisplayName { get => _displayName; init => _displayName = value; }
    internal int? Number { get; init; }

    internal void Localize(Strings strings)
    {
        if (Number is { } number)
            SetProperty(ref _displayName, strings.T("fan.name", number), nameof(DisplayName));
    }

    public required string ShortName { get; init; }

    /// <summary>Доступно ли программное управление скоростью этого вентилятора.</summary>
    public bool Controllable { get; init; }

    /// <summary>Обороты в минуту; null, если датчик недоступен в этом кадре.</summary>
    public float? Rpm
    {
        get => _rpm;
        set
        {
            if (!SetProperty(ref _rpm, value)) return;
            NotifyValueChanged();
            OnPropertyChanged(nameof(RpmText));
        }
    }

    /// <summary>Текущий заданный процент скорости при программном управлении.</summary>
    public float? Percent
    {
        get => _percent;
        set
        {
            if (SetProperty(ref _percent, value)) NotifyValueChanged();
        }
    }

    public bool Enabled
    {
        get => _enabled;
        set => SetProperty(ref _enabled, value);
    }

    /// <summary>Применяет один снимок вентилятора без промежуточного кадра и повторных уведомлений.</summary>
    internal void UpdateValues(float? rpm, float? percent)
    {
        var rpmChanged = !Nullable.Equals(_rpm, rpm);
        var percentChanged = !Nullable.Equals(_percent, percent);
        if (!rpmChanged && !percentChanged) return;

        _rpm = rpm;
        _percent = percent;
        if (rpmChanged) OnPropertyChanged(nameof(Rpm));
        if (percentChanged) OnPropertyChanged(nameof(Percent));
        NotifyValueChanged();
        if (rpmChanged) OnPropertyChanged(nameof(RpmText));
    }

    public string RpmText => Rpm is { } value ? $"{value:F0} RPM" : "—";

    float[] IDisplayRow.Thresholds => RpmThresholds;
    float? IDisplayRow.Value => Rpm;

    public string ValueText => (Rpm, Percent) switch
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

    private void NotifyValueChanged()
    {
        OnPropertyChanged(nameof(IDisplayRow.Value));
        OnPropertyChanged(nameof(IDisplayRow.ValueText));
        OnPropertyChanged(nameof(IDisplayRow.CompactValueText));
        OnPropertyChanged(nameof(IDisplayRow.IconLabel));
    }
}
