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
    private string _iconLabel = "";
    private DisplayColor _valueColor;
    private bool _isFull = true;
    private bool _isCompact;
    private bool _showSeparator;
    private double _rowHeight = 36;

    internal WidgetRowViewModel(IDisplayRow source)
    {
        Source = source;
        FullName = source is FanReading ? FanName(source.ShortName) : source.DisplayName;
        Source.PropertyChanged += OnSourceChanged;
        RefreshValue();
    }

    internal IDisplayRow Source { get; }
    public string FullName { get; }
    public string ShortName => Source.ShortName;
    public string ValueText { get => _valueText; private set => SetProperty(ref _valueText, value); }
    public string CompactValueText { get => _compactValueText; private set => SetProperty(ref _compactValueText, value); }
    public string IconLabel { get => _iconLabel; private set => SetProperty(ref _iconLabel, value); }
    public DisplayColor ValueColor { get => _valueColor; private set => SetProperty(ref _valueColor, value); }
    public bool IsFull { get => _isFull; private set => SetProperty(ref _isFull, value); }
    public bool IsCompact { get => _isCompact; private set => SetProperty(ref _isCompact, value); }
    public bool ShowSeparator { get => _showSeparator; private set => SetProperty(ref _showSeparator, value); }
    public double RowHeight { get => _rowHeight; private set => SetProperty(ref _rowHeight, value); }

    internal void SetLayout(WidgetLayout layout, int index)
    {
        IsFull = layout == WidgetLayout.Full;
        IsCompact = layout != WidgetLayout.Full;
        ShowSeparator = layout == WidgetLayout.CompactHorizontal && index > 0;
        RowHeight = layout == WidgetLayout.Full ? 36 : 28;
    }

    internal void RefreshValue()
    {
        ValueText = Source.ValueText;
        CompactValueText = Source.CompactValueText;
        IconLabel = Source.IconLabel;
        ValueColor = DisplayColorScale.ForValue(Source.Value, Source.Thresholds);
    }

    private void OnSourceChanged(object? sender, PropertyChangedEventArgs args)
    {
        // Модель публикует несколько вычисляемых подписей; Value — единый сигнал нового кадра.
        if (string.IsNullOrEmpty(args.PropertyName)
            || args.PropertyName == nameof(IDisplayRow.Value)) RefreshValue();
    }

    public void Dispose() => Source.PropertyChanged -= OnSourceChanged;

    private static string FanName(string name) =>
        name.StartsWith("Fan", StringComparison.OrdinalIgnoreCase) && name.Length > 3
            ? $"Fan {name[3..]}" : name;
}
