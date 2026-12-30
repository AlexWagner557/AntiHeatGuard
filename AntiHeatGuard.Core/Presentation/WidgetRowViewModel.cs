using System.ComponentModel;

namespace SysTempControl;

public enum WidgetLayout
{
    Full,
    CompactHorizontal,
    CompactVertical
}

/// <summary>Стабильная строка виджета: значения обновляются без пересоздания элемента.</summary>
public sealed class WidgetRowViewModel : ObservableObject, IDisposable
{
    private string _valueText = "";
    private string _compactValueText = "";
    private string _compactWidthSample = "";
    private string _iconLabel = "";
    private DisplayColor _valueColor;
    private bool _isFull = true;
    private bool _isCompact;
    private bool _showGraph;
    private bool _showSeparator;
    private double _rowHeight = 36;

    internal WidgetRowViewModel(IDisplayRow source)
    {
        Source = source;
        Source.PropertyChanged += OnSourceChanged;
        if (source.Enabled) RefreshValue();
    }

    internal IDisplayRow Source { get; }
    public string FullName => Source.DisplayName;
    public string ShortName => Source.ShortName;
    public string ValueText { get => _valueText; private set => SetProperty(ref _valueText, value); }
    public string CompactValueText { get => _compactValueText; private set => SetProperty(ref _compactValueText, value); }
    public string CompactWidthSample { get => _compactWidthSample; private set => SetProperty(ref _compactWidthSample, value); }
    public string IconLabel { get => _iconLabel; private set => SetProperty(ref _iconLabel, value); }
    public DisplayColor ValueColor { get => _valueColor; private set => SetProperty(ref _valueColor, value); }
    public ResourceReading? Resource => Source as ResourceReading;
    public bool ShowGraph { get => _showGraph; private set => SetProperty(ref _showGraph, value); }
    public bool IsFull { get => _isFull; private set => SetProperty(ref _isFull, value); }
    public bool IsCompact { get => _isCompact; private set => SetProperty(ref _isCompact, value); }
    public bool ShowSeparator { get => _showSeparator; private set => SetProperty(ref _showSeparator, value); }
    public double RowHeight { get => _rowHeight; private set => SetProperty(ref _rowHeight, value); }

    // В Orbitron ноль имеет максимальную ширину. Резервируем до пяти цифр RPM
    // или трёх цифр температуры до запятой в том же шрифте и масштабе.
    internal static string HorizontalSample(IDisplayRow row) =>
        row switch
        {
            FanReading => "00000",
            ResourceReading { Kind: ResourceKind.Network } => "↓0.0M ↑0.0M",
            ResourceReading => "100%",
            _ => "000,0 C"
        };

    internal void SetLayout(WidgetLayout layout, int index)
    {
        var horizontal = layout == WidgetLayout.CompactHorizontal;
        ShowGraph = (layout == WidgetLayout.Full && Resource is not null)
            || (horizontal && Resource?.Kind == ResourceKind.Network);
        var reserveWidth = horizontal
            || (layout == WidgetLayout.CompactVertical && Resource is not null);
        CompactWidthSample = reserveWidth ? HorizontalSample(Source) : "";
        IsFull = layout == WidgetLayout.Full && Resource is null;
        IsCompact = layout != WidgetLayout.Full;
        ShowSeparator = layout == WidgetLayout.CompactHorizontal && index > 0;
        RowHeight = IsCompact ? 28 : ShowGraph ? 76 : 36;
    }

    internal void RefreshValue()
    {
        ValueText = Source.ValueText;
        CompactValueText = Source.CompactValueText;
        IconLabel = Source.IconLabel;
        ValueColor = Resource?.Kind == ResourceKind.Network
            ? new DisplayColor(241, 113, 163)
            : DisplayColorScale.ForValue(Source.Value, Source.Thresholds);
    }

    private void OnSourceChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (!Source.Enabled) return;
        if (args.PropertyName == nameof(IDisplayRow.DisplayName)) OnPropertyChanged(nameof(FullName));
        // Модель публикует несколько вычисляемых подписей; Value — единый сигнал нового кадра.
        if (string.IsNullOrEmpty(args.PropertyName)
            || args.PropertyName is nameof(IDisplayRow.Value) or nameof(IDisplayRow.Enabled)) RefreshValue();
    }

    public void Dispose() => Source.PropertyChanged -= OnSourceChanged;
}
