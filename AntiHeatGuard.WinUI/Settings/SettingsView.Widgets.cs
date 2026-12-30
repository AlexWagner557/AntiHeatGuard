using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using SysTempControl;

namespace AntiHeatGuard.WinUI;

public sealed partial class SettingsView
{
    private WidgetItems? _temperatures;
    private WidgetItems? _resources;

    // Скрытая вкладка не должна форматировать значения и удерживать строки прежнего источника.
    private void DetachLiveItems()
    {
        if (_currentPage == TemperaturePage)
        {
            TemperatureItems.ItemsSource = null;
            _temperatures = null;
        }
        else if (_currentPage == ResourcesPage)
        {
            _app.ResourceWidget.RowsChanged -= LoadResourceItems;
            ResourceLoading.IsActive = false;
            ResourceItems.ItemsSource = null;
            _resources = null;
        }
    }

    private void LoadTemperatureItems()
    {
        var rows = _app.Hardware.Readings.Cast<IDisplayRow>().Concat(_app.Hardware.FanReadings);
        _temperatures = new WidgetItems(rows, _app.Settings.TemperatureOrder);
        TemperatureItems.ItemsSource = _temperatures.Items;
    }

    private void LoadResourceItems()
    {
        var controller = _app.ResourceWidget;
        ResourceLoading.IsActive = controller.Rows.Length == 0 && !controller.DiscoveryFailed;
        ResourceError.Visibility = controller.DiscoveryFailed ? Visibility.Visible : Visibility.Collapsed;
        _resources = new WidgetItems(controller.Rows, _app.Settings.ResourceOrder, Loc.Current);
        ResourceItems.ItemsSource = _resources.Items;
    }

    private void MoveItem_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { DataContext: WidgetItem item, Tag: string direction }) return;
        var resources = item.Source is ResourceReading;
        var list = resources ? _resources : _temperatures;
        if (list?.Move(item, direction == "Up" ? -1 : 1) == true)
            _app.SaveWidgetOrder(resources);
    }

    private void WidgetItem_Toggled(object sender, RoutedEventArgs e)
    {
        if (_loading || sender is not ToggleSwitch { DataContext: WidgetItem item } toggle
            || toggle.IsOn == item.Source.Enabled) return;
        _app.SelectWidgetItem(item.Source, toggle.IsOn);
    }
}
