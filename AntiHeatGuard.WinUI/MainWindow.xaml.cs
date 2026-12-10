using System.Linq;
using Microsoft.UI.Xaml;
using SysTempControl;

namespace AntiHeatGuard.WinUI;

/// <summary>
/// Первый шаг миграции: окно со списком температур из общего ядра.
/// Трей, виджет и настройки переносятся следующими этапами.
/// </summary>
public sealed partial class MainWindow : Window
{
    private readonly SensorService _sensors;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(2) };

    public MainWindow()
    {
        InitializeComponent();

        _sensors = new SensorService(log => System.Diagnostics.Debug.WriteLine(log));
        RefreshReadings();

        _timer.Tick += (_, _) => RefreshReadings();
        _timer.Start();
        Closed += async (_, _) => await _sensors.StopAsync();
    }

    private void RefreshReadings()
    {
        _sensors.ApplyLatest(); // только на UI-потоке, как и в WinForms-хосте
        SensorList.ItemsSource = _sensors.Readings
            .Select(reading => $"{reading.DisplayName} — {reading.TemperatureText}")
            .ToArray();
    }
}
