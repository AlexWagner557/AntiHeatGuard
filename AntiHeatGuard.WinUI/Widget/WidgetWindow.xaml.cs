using Microsoft.UI;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Documents;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using SysTempControl;
using System.Runtime.InteropServices;
using Windows.Graphics;

namespace AntiHeatGuard.WinUI;

/// <summary>
/// Виджет на рабочем столе: безрамочное акриловое окно с показаниями.
/// Полный и компактные (горизонтальный/вертикальный) режимы, перетаскивание
/// за любое место, «поверх окон» — в контекстном меню виджета.
/// </summary>
public sealed partial class WidgetWindow : Window
{
    internal enum WidgetStyle { Full, CompactHorizontal, CompactVertical }

    private const int FullWidth = 540;
    private static readonly FontFamily SensorFont = new("ms-appx:///Assets/Orbitron-Bold.ttf#Orbitron");

    private readonly AppWindow _appWindow;
    private readonly OverlappedPresenter _presenter;
    private IReadOnlyList<IDisplayRow> _readings = [];
    private WidgetStyle _style = WidgetStyle.Full;

    internal event Action? CloseRequested;

    public WidgetWindow()
    {
        InitializeComponent();

        var hwnd = WinRT.Interop.WindowNative.GetWindowHandle(this);
        var id = Microsoft.UI.Win32Interop.GetWindowIdFromWindow(hwnd);
        _appWindow = AppWindow.GetFromWindowId(id);
        _presenter = (OverlappedPresenter)_appWindow.Presenter;
        _presenter.SetBorderAndTitleBar(false, false);
        _presenter.IsResizable = false;
        _presenter.IsAlwaysOnTop = true;
        SystemBackdrop = new DesktopAcrylicBackdrop();

        Root.PointerPressed += OnDragStart;
        PlaceBottomRight();
    }

    internal void Update(IReadOnlyList<SensorReading> readings, IReadOnlyList<FanReading> fans)
    {
        _readings = readings.Cast<IDisplayRow>().Concat(fans).ToArray();
        UpdateRows();
    }

    private void UpdateRows()
    {
        var enabled = _readings.Where(row => row.Enabled).ToArray();
        RebuildItems(enabled);
        ResizeToContent(enabled.Length);
    }

    private void RebuildItems(IDisplayRow[] enabled)
    {
        Items.Children.Clear();
        Items.Orientation = _style == WidgetStyle.CompactHorizontal
            ? Orientation.Horizontal : Orientation.Vertical;

        foreach (var reading in enabled)
        {
            var color = TrayIconRenderer.ColorFor(reading.Value, reading.Thresholds);
            var brush = new SolidColorBrush(Windows.UI.Color.FromArgb(255, color.R, color.G, color.B));
            var text = new TextBlock
            {
                FontFamily = SensorFont,
                FontSize = _style == WidgetStyle.Full ? 15 : 14
            };

            if (_style == WidgetStyle.Full)
            {
                text.Inlines.Add(new Run
                {
                    Text = reading.DisplayName + " — ",
                    Foreground = (Brush)Application.Current.Resources["TextFillColorSecondaryBrush"]
                });
                text.Inlines.Add(new Run { Text = reading.ValueText, Foreground = brush, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold });
            }
            else
            {
                text.Inlines.Add(new Run
                {
                    Text = reading.ShortName + " ",
                    Foreground = (Brush)Application.Current.Resources["TextFillColorSecondaryBrush"]
                });
                text.Inlines.Add(new Run { Text = reading.CompactValueText, Foreground = brush, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold });
                if (_style == WidgetStyle.CompactHorizontal && reading != enabled[^1])
                    text.Inlines.Add(new Run
                    {
                        Text = "  |  ",
                        Foreground = (Brush)Application.Current.Resources["TextFillColorSecondaryBrush"]
                    });
            }
            Items.Children.Add(text);
        }
    }

    private void ResizeToContent(int count)
    {
        var (width, height) = _style switch
        {
            WidgetStyle.Full => (FullWidth, 30 + Math.Max(1, count) * 34),
            WidgetStyle.CompactHorizontal => (Math.Max(220, count * 150 + 30), 52),
            _ => (220, 26 + Math.Max(1, count) * 32)
        };
        var current = _appWindow.Size;
        if (current.Width != width || current.Height != height)
            _appWindow.Resize(new SizeInt32(width, height));
    }

    private void PlaceBottomRight()
    {
        var area = DisplayArea.GetFromWindowId(_appWindow.Id, DisplayAreaFallback.Primary);
        if (area is null) return;
        var work = area.WorkArea;
        _appWindow.Resize(new SizeInt32(FullWidth, 240));
        _appWindow.Move(new PointInt32(
            work.X + work.Width - FullWidth - 24,
            work.Y + work.Height - 240 - 24));
    }

    private void SetStyle(WidgetStyle style)
    {
        _style = style;
        UpdateRows();
    }

    private void StyleFull_Click(object sender, RoutedEventArgs e) => SetStyle(WidgetStyle.Full);
    private void StyleCompactH_Click(object sender, RoutedEventArgs e) => SetStyle(WidgetStyle.CompactHorizontal);
    private void StyleCompactV_Click(object sender, RoutedEventArgs e) => SetStyle(WidgetStyle.CompactVertical);

    private void TopMost_Click(object sender, RoutedEventArgs e) =>
        _presenter.IsAlwaysOnTop = TopMostToggle.IsChecked;

    private void CloseWidget_Click(object sender, RoutedEventArgs e) => CloseRequested?.Invoke();

    // Перетаскивание за любую точку: отдаём системе стандартный HTCAPTION.
    private void OnDragStart(object sender, PointerRoutedEventArgs e)
    {
        var point = e.GetCurrentPoint(Root);
        if (!point.Properties.IsLeftButtonPressed) return;
        var hwnd = WinRT.Interop.WindowNative.GetWindowHandle(this);
        ReleaseCapture();
        SendMessage(hwnd, WmNcLButtonDown, HtCaption, IntPtr.Zero);
    }

    private const int WmNcLButtonDown = 0x00A1;
    private static readonly IntPtr HtCaption = new(2);

    [DllImport("user32.dll")]
    private static extern bool ReleaseCapture();

    [DllImport("user32.dll")]
    private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);
}
