using System.Linq;
using Microsoft.UI.Xaml;
using SysTempControl;

namespace AntiHeatGuard.WinUI;

/// <summary>
/// Первый шаг миграции: окно со списком температур и оборотов вентиляторов
/// из общего ядра. Управление вентиляторами здесь не включается (только чтение).
/// Трей, виджет и настройки переносятся следующими этапами.
/// </summary>
public sealed partial class MainWindow : Window
{
    private readonly SensorService _sensors;
    private readonly FanService _fans;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(2) };

    public MainWindow()
    {
        InitializeComponent();

        _sensors = new SensorService(log => System.Diagnostics.Debug.WriteLine(log));
        _fans = new FanService(log => System.Diagnostics.Debug.WriteLine(log));
        RefreshReadings();

        _sensors.StartPolling();
        _fans.StartPolling();
        _timer.Tick += (_, _) => RefreshReadings();
        _timer.Start();
        Closed += async (_, _) =>
        {
            await _sensors.StopAsync();
            await _fans.StopAsync();
        };
    }

    private void RefreshReadings()
    {
        // ApplyLatest — только на UI-потоке, как и в WinForms-хосте.
        _sensors.ApplyLatest();
        _fans.ApplyLatest();
        SensorList.ItemsSource = _sensors.Readings
            .Select(reading => $"{reading.DisplayName} — {reading.TemperatureText}")
            .ToArray();
        FansHeader.Text = $"Вентиляторы: {_fans.Readings.Count} (только чтение)";
        FanList.ItemsSource = _fans.Readings
            .Select(fan => $"{fan.DisplayName} — {fan.RpmText}" +
                (fan.Percent is { } percent ? $" · {percent:F0}%" : "") +
                (fan.Controllable ? "" : " (нет управления)"))
            .ToArray();
    }
}
