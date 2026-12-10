using Microsoft.UI.Xaml;

namespace AntiHeatGuard.WinUI;

/// <summary>Точка входа WinUI 3 хоста. Разделяет ядро с WinForms-версией.</summary>
public partial class App : Application
{
    public App()
    {
        InitializeComponent();
        UnhandledException += (_, args) => args.Handled = true; // заглушка до общего журнала
    }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        var window = new MainWindow();
        window.Activate();
    }
}
