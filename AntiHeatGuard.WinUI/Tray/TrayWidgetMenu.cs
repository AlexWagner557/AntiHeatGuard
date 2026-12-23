using Microsoft.UI.Xaml.Controls;
using SysTempControl;
using System.ComponentModel;

namespace AntiHeatGuard.WinUI;

/// <summary>Одинаковые команды обоих виджетов. Подписки меняются только при смене списка.</summary>
internal sealed class TrayWidgetMenu : IDisposable
{
    private readonly Strings _strings;
    private readonly Action<IDisplayRow, bool> _select;
    private readonly ToggleMenuFlyoutItem _enabled;
    private readonly Dictionary<IDisplayRow, (ToggleMenuFlyoutItem Item, string Label)> _items = [];

    internal MenuFlyoutSubItem Menu { get; }

    internal TrayWidgetMenu(Strings strings, string title, Action toggle, Action<IDisplayRow, bool> select)
    {
        _strings = strings;
        _select = select;
        Menu = new MenuFlyoutSubItem { Text = strings.T(title) };
        _enabled = TrayController.Toggle(strings.T("menu.enableWidget"), false, toggle);
        Menu.Items.Add(_enabled);
        Menu.Items.Add(new MenuFlyoutSeparator());
        Menu.Items.Add(new MenuFlyoutItem { Text = strings.T("menu.show"), IsEnabled = false });
    }

    internal void SetEnabled(bool enabled)
    {
        if (_enabled.IsChecked != enabled) _enabled.IsChecked = enabled;
    }

    internal void SetRows(IEnumerable<IDisplayRow> rows, List<string> order, bool failed = false)
    {
        DetachRows();
        var counts = new Dictionary<string, int>();
        foreach (var row in WidgetItems.Sorted(rows, order))
        {
            var label = row is ResourceReading resource ? ResourceLabel(resource) : row.DisplayName;
            var count = counts[label] = counts.GetValueOrDefault(label) + 1;
            if (count > 1) label += $" ({count})";

            var item = TrayController.Toggle(Label(row, label), row.Enabled, () => _select(row, !row.Enabled));
            Menu.Items.Add(item);
            _items.Add(row, (item, label));
            row.PropertyChanged += OnRowChanged;
        }

        if (_items.Count == 0)
            Menu.Items.Add(new MenuFlyoutItem
            {
                Text = _strings.T(failed ? "ui.counterError" : "menu.startupLoading"),
                IsEnabled = false
            });
    }

    private static string ResourceLabel(ResourceReading row) => row.Kind switch
    {
        ResourceKind.Network => $"{row.ShortName} — {row.DisplayName}",
        ResourceKind.Gpu when row.HasDescription => $"{row.ShortName} — {row.Description}",
        _ => row.DisplayName
    };

    private static string Label(IDisplayRow row, string label) =>
        row is SensorReading { Temperature: not null } sensor ? $"{label} — {sensor.TemperatureText}" : label;

    private void OnRowChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (args.PropertyName is not (nameof(IDisplayRow.Enabled) or nameof(SensorReading.TemperatureText))
            || sender is not IDisplayRow row || !_items.TryGetValue(row, out var entry)) return;
        if (args.PropertyName == nameof(IDisplayRow.Enabled)) entry.Item.IsChecked = row.Enabled;
        else entry.Item.Text = Label(row, entry.Label);
    }

    private void DetachRows()
    {
        foreach (var row in _items.Keys) row.PropertyChanged -= OnRowChanged;
        _items.Clear();
        while (Menu.Items.Count > 3) Menu.Items.RemoveAt(Menu.Items.Count - 1);
    }

    public void Dispose() => DetachRows();
}
