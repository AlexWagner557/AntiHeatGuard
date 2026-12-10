using Microsoft.UI.Xaml;
using SysTempControl;

namespace AntiHeatGuard.WinUI;

/// <summary>
/// Точка входа WinUI 3 хоста. Владеет сервисами ядра и треем;
/// окно открывается по требованию и не нужно для работы трея.
/// </summary>
public partial class App : Application
{
    internal SensorService Sensors { get; private set; } = null!;
    internal FanService Fans { get; private set; } = null!;

    private TrayController? _tray;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(2) };
    private MainWindow? _window;
    private WidgetWindow? _widget;

    public App()
    {
        InitializeComponent();
        UnhandledException += (_, args) =>
        {
            try
            {
                System.IO.File.AppendAllText(
                    System.IO.Path.Combine(System.AppContext.BaseDirectory, "winui-crash.log"),
                    $"{System.DateTime.Now:u} {args.Exception}\n");
            }
            catch { /* журнал не должен ронять приложение */ }
            args.Handled = true;
        };
    }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        Sensors = new SensorService(Log);
        Fans = new FanService(Log);
        Sensors.StartPolling();
        Fans.StartPolling();

        _tray = new TrayController(ShowWindow, ToggleWidget, ExitApp);
        Refresh();
        _timer.Tick += (_, _) => Refresh();
        _timer.Start();
    }

    private void Refresh()
    {
        Sensors.ApplyLatest();
        Fans.ApplyLatest();
        _tray?.Update(Sensors.Readings);
        _widget?.Update(Sensors.Readings, Fans.Readings);
    }

    private void ToggleWidget(bool show)
    {
        if (show)
        {
            if (_widget is null)
            {
                _widget = new WidgetWindow();
                _widget.CloseRequested += () => ToggleWidget(false);
                _widget.Closed += (_, _) =>
                {
                    _widget = null;
                    _tray?.SetWidgetChecked(false);
                };
            }
            _widget.Activate();
            _widget.Update(Sensors.Readings, Fans.Readings);
        }
        else
        {
            _widget?.Close();
            _widget = null;
        }
        _tray?.SetWidgetChecked(show);
    }

    private void ShowWindow()
    {
        if (_window is null)
        {
            _window = new MainWindow();
            _window.Closed += (_, _) => _window = null;
        }
        _window.Activate();
    }

    private void ExitApp()
    {
        _timer.Stop();
        _widget?.Close();
        _tray?.Dispose();
        _window?.Close();
        Sensors.StopAsync().Wait(TimeSpan.FromSeconds(2));
        Fans.StopAsync().Wait(TimeSpan.FromSeconds(2));
        Exit();
    }

    private static void Log(string message) => System.Diagnostics.Debug.WriteLine(message);
}
