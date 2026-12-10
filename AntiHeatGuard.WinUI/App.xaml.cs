using Microsoft.UI.Xaml;

namespace AntiHeatGuard.WinUI;

/// <summary>Точка входа WinUI 3 хоста. Разделяет ядро с WinForms-версией.</summary>
public partial class App : Application
{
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
        var window = new MainWindow();
        window.Activate();
    }
}
