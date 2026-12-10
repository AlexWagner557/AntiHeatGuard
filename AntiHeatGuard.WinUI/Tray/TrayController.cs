using H.NotifyIcon;
using Microsoft.UI.Xaml.Controls;
using SysTempControl;
using System.Windows.Input;

namespace AntiHeatGuard.WinUI;

/// <summary>
/// Трей: иконка с температурой основного датчика и меню на WinUI MenuFlyout.
/// Пункты датчиков пока информационные; переключение — на этапе настроек.
/// </summary>
internal sealed class TrayController : IDisposable
{
    private readonly TaskbarIcon _tray;
    private readonly List<MenuFlyoutItem> _sensorItems = [];
    private readonly ToggleMenuFlyoutItem _widgetToggle;
    private RenderedIcon? _icon;

    internal TrayController(Action openWindow, Action<bool> toggleWidget, Action exit)
    {
        var menu = new MenuFlyout();
        menu.Items.Add(new MenuFlyoutSeparator());
        _widgetToggle = new ToggleMenuFlyoutItem { Text = "Виджет" };
        _widgetToggle.Click += (_, _) => toggleWidget(_widgetToggle.IsChecked);
        menu.Items.Add(_widgetToggle);
        var open = new MenuFlyoutItem { Text = "Открыть окно" };
        open.Click += (_, _) => openWindow();
        var quit = new MenuFlyoutItem { Text = "Выход" };
        quit.Click += (_, _) => exit();
        menu.Items.Add(open);
        menu.Items.Add(quit);

        _tray = new TaskbarIcon
        {
            ToolTipText = "Anti Heat Guard",
            ContextFlyout = menu,
            DoubleClickCommand = new SimpleCommand(openWindow)
        };
        _tray.ForceCreate(); // создание из кода, без XAML-дерева
    }

    internal void Update(IReadOnlyList<SensorReading> readings)
    {
        EnsureSensorItems(readings);

        var primary = readings.FirstOrDefault(r => r.Group == SensorGroup.Cpu && r.Temperature is not null)
            ?? readings.FirstOrDefault(r => r.Temperature is not null);

        var label = primary?.Temperature is { } temperature && float.IsFinite(temperature)
            ? ((int)MathF.Round(temperature)).ToString()
            : "--";
        var next = TrayIconRenderer.Create(label,
            TrayIconRenderer.ColorFor(primary?.Temperature, primary?.Thresholds ?? []));
        var previous = _icon;
        _icon = next;
        _tray.Icon = next.Icon;
        previous?.Dispose();

        _tray.ToolTipText = primary is null
            ? "Anti Heat Guard — нет данных"
            : $"Anti Heat Guard — {primary.DisplayName}: {primary.TemperatureText}";

        for (var i = 0; i < readings.Count; i++)
            _sensorItems[i].Text = $"{readings[i].DisplayName} — {readings[i].TemperatureText}";
    }

    /// <summary>Синхронизирует галочку «Виджет» при закрытии виджета из его собственного меню.</summary>
    internal void SetWidgetChecked(bool isChecked) => _widgetToggle.IsChecked = isChecked;

    private void EnsureSensorItems(IReadOnlyList<SensorReading> readings)
    {
        if (_sensorItems.Count == readings.Count) return;
        var menu = (MenuFlyout)_tray.ContextFlyout!;
        foreach (var item in _sensorItems)
            menu.Items.Remove(item);
        _sensorItems.Clear();
        // Информационные строки датчиков — перед первым разделителем.
        for (var i = 0; i < readings.Count; i++)
        {
            var item = new MenuFlyoutItem { Text = readings[i].DisplayName, IsEnabled = false };
            _sensorItems.Add(item);
            menu.Items.Insert(i, item);
        }
    }

    public void Dispose()
    {
        _tray.Dispose();
        _icon?.Dispose();
    }

    private sealed class SimpleCommand(Action action) : ICommand
    {
        public event EventHandler? CanExecuteChanged { add { } remove { } }
        public bool CanExecute(object? parameter) => true;
        public void Execute(object? parameter) => action();
    }
}
