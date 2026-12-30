using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using SysTempControl;
using Windows.Graphics;

namespace AntiHeatGuard.WinUI;

/// <summary>Положение, заголовок и системный фон окна настроек.</summary>
public sealed partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        ConfigureWindow();
        Title = Loc.T("settings.title");
        ApplyAppearance(((App)Application.Current).Settings);
        Closed += (_, _) => View.OnWindowClosed();
    }

    internal void ReloadPower() => View.ReloadPower();

    internal void ReloadHardware() => View.ReloadHardware();

    internal void ShowIssues() => View.ShowIssues();

    internal void ReloadWidgetSettings() => View.ReloadWidgetSettings();

    internal void RefreshFanModes() => View.RefreshFanModes();

    internal void OnLanguageChanged()
    {
        Title = Loc.T("settings.title");
        View.OnLanguageChanged();
    }

    internal void ApplyAppearance(AppSettings settings)
    {
        SystemBackdrop = settings.UiTransparency ? AcrylicAppearance.CreateBackdrop(settings) : null;
        View.ApplyAppearance(settings);
    }

    private void ConfigureWindow()
    {
        var area = DisplayArea.GetFromWindowId(AppWindow.Id, DisplayAreaFallback.Primary);
        var work = area?.WorkArea ?? new RectInt32(0, 0, 1920, 1080);
        var width = Math.Min(1500, Math.Max(1100, work.Width - 80));
        var height = Math.Min(860, Math.Max(700, work.Height - 80));
        AppWindow.MoveAndResize(new RectInt32(
            work.X + Math.Max(0, (work.Width - width) / 2),
            work.Y + Math.Max(0, (work.Height - height) / 2), width, height));
    }
}
