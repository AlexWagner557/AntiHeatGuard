using System.Linq;
using Microsoft.UI.Xaml;
using SysTempControl;

namespace AntiHeatGuard.WinUI;

/// <summary>
/// Окно со списком температур и оборотов вентиляторов из общего ядра.
/// Сервисы принадлежат приложению: закрытие окна не останавливает трей.
/// Управление вентиляторами здесь не включается (только чтение).
/// </summary>
public sealed partial class MainWindow : Window
{
    private readonly SensorService _sensors;
    private readonly FanService _fans;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(2) };

    public MainWindow()
    {
        InitializeComponent();

        var app = (App)Application.Current;
        _sensors = app.Sensors;
        _fans = app.Fans;
        RefreshReadings();

        _timer.Tick += (_, _) => RefreshReadings();
        _timer.Start();
        Closed += (_, _) => _timer.Stop();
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
