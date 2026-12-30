using System.Collections.ObjectModel;
using System.ComponentModel;

namespace SysTempControl;

/// <summary>Управляет составом и раскладкой виджета; worker-опрос в него не входит.</summary>
public sealed class WidgetViewModel : ObservableObject, IDisposable
{
    private IDisplayRow[] _sources;
    private List<string> _order = [];
    private readonly Dictionary<IDisplayRow, WidgetRowViewModel> _rowsBySource;
    private WidgetLayout _layout = WidgetLayout.Full;
    private bool _disposed;

    public WidgetViewModel(IEnumerable<IDisplayRow> sources)
    {
        _sources = sources.ToArray();
        _rowsBySource = new Dictionary<IDisplayRow, WidgetRowViewModel>(ReferenceEqualityComparer.Instance);
        foreach (var source in _sources)
        {
            _rowsBySource.Add(source, new WidgetRowViewModel(source));
            source.PropertyChanged += OnSourcePropertyChanged;
        }
        RefreshStructure();
    }

    public ObservableCollection<WidgetRowViewModel> Rows { get; } = [];
    public bool IsHorizontal => Layout == WidgetLayout.CompactHorizontal;
    public bool IsVertical => !IsHorizontal;
    internal int StructureVersion { get; private set; }

    public WidgetLayout Layout
    {
        get => _layout;
        private set
        {
            if (!SetProperty(ref _layout, value)) return;
            OnPropertyChanged(nameof(IsHorizontal));
            OnPropertyChanged(nameof(IsVertical));
        }
    }

    internal void SetOrder(List<string> order)
    {
        _order = order;
        RefreshStructure();
    }

    internal static WidgetLayout ParseLayout(string? style) => style switch
    {
        "CompactHorizontal" or "CompactH" => WidgetLayout.CompactHorizontal,
        "CompactVertical" or "CompactV" => WidgetLayout.CompactVertical,
        _ => WidgetLayout.Full
    };

    public void SetLayout(string? style)
    {
        Layout = ParseLayout(style);
        RefreshStructure();
    }

    public void ReplaceSources(IEnumerable<IDisplayRow> sources)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        foreach (var source in _sources) source.PropertyChanged -= OnSourcePropertyChanged;
        for (var index = Rows.Count - 1; index >= 0; index--) Rows.RemoveAt(index);
        foreach (var row in _rowsBySource.Values) row.Dispose();
        _rowsBySource.Clear();

        _sources = sources.ToArray();
        foreach (var source in _sources)
        {
            _rowsBySource.Add(source, new WidgetRowViewModel(source));
            source.PropertyChanged += OnSourcePropertyChanged;
        }
        RefreshStructure();
    }

    private void RefreshStructure()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        var enabled = WidgetItems.Sorted(_sources, _order).Where(source => source.Enabled).ToArray();
        var changed = Rows.Count != enabled.Length
            || !Rows.Select(row => row.Source).SequenceEqual(enabled, ReferenceEqualityComparer.Instance);

        if (changed)
        {
            var enabledSet = new HashSet<IDisplayRow>(enabled, ReferenceEqualityComparer.Instance);
            for (var index = Rows.Count - 1; index >= 0; index--)
                if (!enabledSet.Contains(Rows[index].Source)) Rows.RemoveAt(index);
            for (var index = Rows.Count - 1; index >= enabled.Length; index--)
                Rows.RemoveAt(index);

            for (var index = 0; index < enabled.Length; index++)
            {
                var row = _rowsBySource[enabled[index]];
                var currentIndex = Rows.IndexOf(row);
                if (currentIndex == index) continue;
                if (currentIndex >= 0) Rows.Move(currentIndex, index);
                else Rows.Insert(index, row);
            }
            StructureVersion++;
        }

        for (var index = 0; index < Rows.Count; index++)
            Rows[index].SetLayout(Layout, index);
    }

    private void OnSourcePropertyChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (args.PropertyName == nameof(IDisplayRow.Enabled)) RefreshStructure();
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        foreach (var source in _sources)
            source.PropertyChanged -= OnSourcePropertyChanged;
        Rows.Clear();
        foreach (var row in _rowsBySource.Values) row.Dispose();
        _rowsBySource.Clear();
    }
}
