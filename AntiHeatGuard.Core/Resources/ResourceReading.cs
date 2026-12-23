namespace SysTempControl;

public enum ResourceKind { Cpu, Memory, Disk, Network, Gpu }

// Второе значение — частота в ГГц, занятая память в ГБ или отдача в кбит/с.
internal readonly record struct ResourceSample(double? Value, double? Detail = null, double? Total = null)
{
    internal static ResourceSample WithMemory(double? load, double usedBytes, double totalBytes)
    {
        const double gb = 1L << 30;
        return new(load, usedBytes / gb, totalBytes / gb);
    }
}

public sealed class ResourceReading(ResourceKind kind, string shortName, string displayName, string? description = null, string? id = null)
    : ObservableObject, IDisplayRow
{
    internal const int HistoryLength = 60;
    private static readonly float[] Levels = [0, 25, 50, 75, 95];
    private readonly List<double?> _history = new(HistoryLength);
    private readonly List<double?> _upload = new(HistoryLength);
    private ResourceSample _sample;

    private bool _enabled = true;
    public string Id { get; } = id ?? $"{kind}:{shortName}";
    public ResourceKind Kind => kind;
    public string ShortName => shortName;
    public string DisplayName => displayName;
    public string Title => displayName;
    public string Description => description ?? "";
    public bool HasDescription => Description.Length > 0;
    public bool Enabled
    {
        get => _enabled;
        set => SetProperty(ref _enabled, value);
    }
    public float[] Thresholds => Levels;
    public float? Value => (float?)_sample.Value;
    public string IconLabel => Value?.ToString("F0") ?? "—";
    public IReadOnlyList<double?> History => _history;
    public IReadOnlyList<double?> UploadHistory => _upload;
    internal event Action? HistoryChanged;

    public string CompactValueText => kind == ResourceKind.Network
        ? $"↓{ByteRate(_sample.Value)} ↑{ByteRate(_sample.Detail)}"
        : Value is null ? "—" : $"{Value:F0}%";

    public string ValueText => (kind, _sample.Detail) switch
    {
        (ResourceKind.Network, _) => $"↓{FullRate(_sample.Value)}  ↑{FullRate(_sample.Detail)}",
        (ResourceKind.Cpu, > 0) => $"{CompactValueText}   {_sample.Detail:F2} GHz",
        (ResourceKind.Memory or ResourceKind.Gpu, { } used) when _sample.Total is > 0 =>
            $"{used:F1}/{_sample.Total:F1} GB  ({CompactValueText})",
        _ => CompactValueText
    };

    private static string ByteRate(double? kbps)
    {
        if (kbps is null) return "—";

        var rate = kbps.Value / 8; // кбит/с → КБ/с
        const string units = "KMG";
        int unit = 0;
        // Переходим к следующей единице до того, как округление даст три цифры.
        while (rate >= 99.5 && unit < units.Length - 1)
        {
            rate /= 1000;
            unit++;
        }

        if (rate >= 99.5) return ">99G";
        if (unit > 0 && rate < 9.95)
            return string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{Math.Round(rate, 1, MidpointRounding.AwayFromZero):F1}{units[unit]}");

        return $"{Math.Round(rate, MidpointRounding.AwayFromZero)}{units[unit]}";
    }

    private static string FullRate(double? kbps) => kbps is null ? "—" : Rate(kbps) + "bit/s";

    private static string Rate(double? kbps) => kbps switch
    {
        null => "—",
        >= 1_000_000 => $"{kbps / 1_000_000:F1}G",
        >= 1000 => $"{kbps / 1000:F1}M",
        _ => $"{kbps:F0}K"
    };

    internal void Apply(ResourceSample sample)
    {
        Append(_history, sample.Value);
        if (kind == ResourceKind.Network) Append(_upload, sample.Detail);
        if (_sample != sample)
        {
            _sample = sample;
            OnPropertyChanged(nameof(Value));
            OnPropertyChanged(nameof(ValueText));
        }
        HistoryChanged?.Invoke();
    }

    private static void Append(List<double?> history, double? value)
    {
        if (history.Count == HistoryLength) history.RemoveAt(0);
        history.Add(value);
    }
}
