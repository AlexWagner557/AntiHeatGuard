using System.Collections.ObjectModel;

namespace SysTempControl;

/// <summary>Единый порядок в настройках и во всех видах окна, включая скрытые строки.</summary>
internal sealed class WidgetItems
{
    private readonly List<string> _order;
    internal ObservableCollection<WidgetItem> Items { get; }

    internal WidgetItems(IEnumerable<IDisplayRow> rows, List<string> order, Strings? strings = null)
    {
        _order = order;
        Items = new(Sorted(rows, order).Select(row => new WidgetItem(row, strings)));
        for (int i = 0; i < Items.Count; i++) Items[i].SetPosition(i, Items.Count);
    }

    internal static string Key(IDisplayRow row) => row switch
    {
        SensorReading sensor => $"sensor:{sensor.Id}",
        FanReading fan => $"fan:{fan.Id}",
        ResourceReading resource => resource.Id,
        _ => row.ShortName
    };

    internal static IEnumerable<IDisplayRow> Sorted(IEnumerable<IDisplayRow> rows, List<string> order) =>
        order.Count == 0 ? rows : rows.OrderBy(row =>
        {
            var index = order.IndexOf(Key(row));
            return index < 0 ? int.MaxValue : index;
        });

    internal bool Move(WidgetItem item, int step)
    {
        int from = Items.IndexOf(item), to = from + step;
        if (from < 0 || step is not (-1 or 1) || to < 0 || to >= Items.Count) return false;

        // Сохраняем места временно отключённых устройств.
        foreach (var entry in Items)
        {
            var key = Key(entry.Source);
            if (!_order.Contains(key)) _order.Add(key);
        }
        int a = _order.IndexOf(Key(item.Source)), b = _order.IndexOf(Key(Items[to].Source));
        (_order[a], _order[b]) = (_order[b], _order[a]);
        Items.Move(from, to);
        Items[from].SetPosition(from, Items.Count);
        Items[to].SetPosition(to, Items.Count);
        return true;
    }
}

public sealed class WidgetItem : ObservableObject
{
    internal WidgetItem(IDisplayRow source, Strings? strings)
    {
        Source = source;
        Caption = source switch
        {
            ResourceReading { Kind: ResourceKind.Cpu } => strings?.T("hardware.cpu") ?? source.DisplayName,
            ResourceReading { Kind: ResourceKind.Memory } => strings?.T("hardware.memory") ?? source.DisplayName,
            ResourceReading { Kind: ResourceKind.Gpu } gpu => gpu.Description,
            ResourceReading { HasDescription: true } row => $"{row.DisplayName} · {row.Description}",
            _ => source.DisplayName
        };
    }

    public IDisplayRow Source { get; }
    public string Caption { get; }

    public bool CanMoveUp { get; private set; }
    public bool CanMoveDown { get; private set; }

    internal void SetPosition(int index, int count)
    {
        CanMoveUp = index > 0;
        CanMoveDown = index < count - 1;
        OnPropertyChanged(nameof(CanMoveUp));
        OnPropertyChanged(nameof(CanMoveDown));
    }
}
