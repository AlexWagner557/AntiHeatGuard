using Microsoft.UI;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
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

    private const int FullWidth = 300;
    private const int FullRowHeight = 36;
    private static readonly FontFamily ValueFont = new("ms-appx:///Assets/Orbitron-Bold.ttf#Orbitron");
    private static readonly FontFamily NameFont = new("Segoe UI");

    private readonly IntPtr _hwnd;
    private readonly AppWindow _appWindow;
    private readonly OverlappedPresenter _presenter;
    private readonly DispatcherTimer _positionSaveTimer = new() { Interval = TimeSpan.FromMilliseconds(400) };
    private IReadOnlyList<IDisplayRow> _readings = [];
    private AppSettings? _settings;
    private WidgetStyle _style = WidgetStyle.Full;
    private bool _positionRestored;
    private bool _allowClose;

    internal event Action? CloseRequested;
    internal event Action? PositionChanged;

    public WidgetWindow()
    {
        InitializeComponent();

        _hwnd = WinRT.Interop.WindowNative.GetWindowHandle(this);
        var id = Microsoft.UI.Win32Interop.GetWindowIdFromWindow(_hwnd);
        _appWindow = AppWindow.GetFromWindowId(id);
        _presenter = (OverlappedPresenter)_appWindow.Presenter;
        _presenter.SetBorderAndTitleBar(false, false);
        _presenter.IsResizable = false;
        _presenter.IsAlwaysOnTop = true;
        SystemBackdrop = new DesktopAcrylicBackdrop();

        ConfigureWindow(_hwnd);
        _appWindow.Closing += OnAppWindowClosing;
        _appWindow.Changed += OnAppWindowChanged;
        _positionSaveTimer.Tick += (_, _) => SavePosition();
        Root.PointerPressed += OnDragStart;
    }

    internal void ApplySettings(AppSettings settings)
    {
        _settings = settings;
        if (!_positionRestored)
        {
            RestorePosition(settings);
            _positionRestored = true;
        }

        _style = settings.WidgetStyle switch
        {
            "CompactHorizontal" or "CompactH" => WidgetStyle.CompactHorizontal,
            "CompactVertical" or "CompactV" => WidgetStyle.CompactVertical,
            _ => WidgetStyle.Full
        };
        _presenter.IsAlwaysOnTop = settings.WidgetTopMost;
        UpdateRows();
    }

    internal void ShowWidget()
    {
        _appWindow.Show();
        Activate();
        ConfigureWindow(_hwnd);
    }

    internal void HideWidget()
    {
        FlushPosition();
        _appWindow.Hide();
        ShowWindow(_hwnd, 0); // SW_HIDE: AppWindow.Hide не всегда скрывает отменённое WM_CLOSE.
    }

    internal void CloseForExit()
    {
        FlushPosition();
        _allowClose = true;
        Close();
    }

    private void OnAppWindowChanged(AppWindow sender, AppWindowChangedEventArgs args)
    {
        if (!_positionRestored || !args.DidPositionChange) return;
        _positionSaveTimer.Stop();
        _positionSaveTimer.Start();
    }

    private void SavePosition()
    {
        _positionSaveTimer.Stop();
        if (_settings is null || !_positionRestored) return;
        var position = _appWindow.Position;
        if (_settings.WidgetLeft == position.X && _settings.WidgetTop == position.Y) return;
        _settings.WidgetLeft = position.X;
        _settings.WidgetTop = position.Y;
        PositionChanged?.Invoke();
    }

    private void FlushPosition()
    {
        if (_positionSaveTimer.IsEnabled) SavePosition();
    }

    private void OnAppWindowClosing(AppWindow sender, AppWindowClosingEventArgs args)
    {
        if (_allowClose) return;
        args.Cancel = true;
        // После отмены WM_CLOSE WinUI восстанавливает видимость. Скрываем окно
        // следующей командой очереди, когда обработка закрытия уже завершена.
        DispatcherQueue.TryEnqueue(() => CloseRequested?.Invoke());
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
        Items.Spacing = 0;

        foreach (var reading in enabled)
        {
            var color = TrayIconRenderer.ColorFor(reading.Value, reading.Thresholds);
            var brush = new SolidColorBrush(Windows.UI.Color.FromArgb(255, color.R, color.G, color.B));
            Items.Children.Add(_style == WidgetStyle.Full
                ? CreateFullRow(reading, brush)
                : CreateCompactRow(reading, brush));
            if (_style == WidgetStyle.CompactHorizontal && reading != enabled[^1])
                Items.Children.Add(CreateCompactSeparator());
        }
    }

    private static Border CreateCompactSeparator() => new()
    {
        Width = 1,
        Height = 16,
        Margin = new Thickness(8, 0, 8, 0),
        VerticalAlignment = VerticalAlignment.Center,
        Background = (Brush)Application.Current.Resources["TextFillColorSecondaryBrush"],
        Opacity = 0.35
    };

    private static Grid CreateFullRow(IDisplayRow reading, Brush valueBrush)
    {
        var grid = new Grid { Height = FullRowHeight };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var icon = new Border
        {
            Width = 26,
            Height = 26,
            CornerRadius = new CornerRadius(5),
            Background = valueBrush,
            VerticalAlignment = VerticalAlignment.Center,
            Child = new TextBlock
            {
                Text = reading.IconLabel,
                FontFamily = ValueFont,
                FontSize = 10,
                Foreground = new SolidColorBrush(Microsoft.UI.Colors.Black),
                HorizontalTextAlignment = TextAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            }
        };
        grid.Children.Add(icon);

        var name = new TextBlock
        {
            Text = FullName(reading),
            FontFamily = NameFont,
            FontSize = 12,
            Foreground = (Brush)Application.Current.Resources["TextFillColorSecondaryBrush"],
            TextTrimming = TextTrimming.CharacterEllipsis,
            TextWrapping = TextWrapping.NoWrap,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(8, 0, 12, 0)
        };
        Grid.SetColumn(name, 1);
        grid.Children.Add(name);

        var value = new TextBlock
        {
            Text = reading.ValueText,
            FontFamily = ValueFont,
            FontSize = 16,
            Foreground = valueBrush,
            TextWrapping = TextWrapping.NoWrap,
            VerticalAlignment = VerticalAlignment.Center
        };
        Grid.SetColumn(value, 2);
        grid.Children.Add(value);
        return grid;
    }

    private static Grid CreateCompactRow(IDisplayRow reading, Brush valueBrush)
    {
        var grid = new Grid { Height = 28 };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var name = new TextBlock
        {
            Text = ShortName(reading),
            FontFamily = NameFont,
            FontSize = 12,
            Foreground = (Brush)Application.Current.Resources["TextFillColorSecondaryBrush"],
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 4, 0),
            TextWrapping = TextWrapping.NoWrap
        };
        grid.Children.Add(name);

        var value = new TextBlock
        {
            Text = reading.CompactValueText,
            FontFamily = ValueFont,
            FontSize = 14,
            Foreground = valueBrush,
            VerticalAlignment = VerticalAlignment.Center,
            TextWrapping = TextWrapping.NoWrap
        };
        Grid.SetColumn(value, 1);
        grid.Children.Add(value);
        return grid;
    }

    private static string FullName(IDisplayRow row) => row is FanReading ? FanName(row.ShortName) : row.DisplayName;
    private static string ShortName(IDisplayRow row) => row.ShortName;

    private static string FanName(string name) =>
        name.StartsWith("Fan", StringComparison.OrdinalIgnoreCase) && name.Length > 3
            ? $"Fan {name[3..]}" : name;

    private void ResizeToContent(int count)
    {
        var scale = Root.XamlRoot?.RasterizationScale ?? 1.0;
        int width;
        int height;
        if (_style == WidgetStyle.Full)
        {
            width = FullWidth;
            height = (int)Math.Ceiling((16 + Math.Max(1, count) * FullRowHeight) * scale);
        }
        else
        {
            Items.Measure(new Windows.Foundation.Size(double.PositiveInfinity, double.PositiveInfinity));
            width = Math.Max(120, (int)Math.Ceiling((Items.DesiredSize.Width + 24) * scale));
            height = Math.Max(44, (int)Math.Ceiling((Items.DesiredSize.Height + 16) * scale));
        }

        var current = _appWindow.Size;
        if (current.Width != width || current.Height != height)
            _appWindow.Resize(new SizeInt32(width, height));
        KeepInsideWorkArea(width, height);
    }

    private void KeepInsideWorkArea(int width, int height)
    {
        var area = DisplayArea.GetFromWindowId(_appWindow.Id, DisplayAreaFallback.Primary);
        if (area is null) return;
        var work = area.WorkArea;
        var position = _appWindow.Position;
        var x = Math.Min(position.X, work.X + work.Width - width - 12);
        var y = Math.Min(position.Y, work.Y + work.Height - height - 12);
        x = Math.Max(work.X + 12, x);
        y = Math.Max(work.Y + 12, y);
        if (x != position.X || y != position.Y)
            _appWindow.Move(new PointInt32(x, y));
    }

    private void RestorePosition(AppSettings settings)
    {
        _appWindow.Resize(new SizeInt32(FullWidth, 240));
        if (settings.WidgetLeft != -1 && settings.WidgetTop != -1)
        {
            _appWindow.Move(new PointInt32(settings.WidgetLeft, settings.WidgetTop));
            return;
        }

        var area = DisplayArea.GetFromWindowId(_appWindow.Id, DisplayAreaFallback.Primary);
        if (area is null) return;
        var work = area.WorkArea;
        _appWindow.Move(new PointInt32(
            work.X + work.Width - FullWidth - 24,
            work.Y + work.Height - 240 - 24));
    }

    // Перетаскивание за любую точку: отдаём системе стандартный HTCAPTION.
    private void OnDragStart(object sender, PointerRoutedEventArgs e)
    {
        var point = e.GetCurrentPoint(Root);
        if (!point.Properties.IsLeftButtonPressed) return;
        var hwnd = WinRT.Interop.WindowNative.GetWindowHandle(this);
        ReleaseCapture();
        SendMessage(hwnd, WmNcLButtonDown, HtCaption, IntPtr.Zero);
    }

    private static void ConfigureWindow(IntPtr hwnd)
    {
        // ToolWindow не попадает в панель задач и Alt+Tab.
        const int exStyle = -20;
        const long appWindow = 0x00040000;
        const long toolWindow = 0x00000080;
        var style = GetWindowLongPtr(hwnd, exStyle).ToInt64();
        SetWindowLongPtr(hwnd, exStyle, new IntPtr((style & ~appWindow) | toolWindow));

        const int windowStyle = -16;
        const long bordered = 0x00800000 | 0x00400000 | 0x00040000; // BORDER | DLGFRAME | THICKFRAME
        var normalStyle = GetWindowLongPtr(hwnd, windowStyle).ToInt64();
        SetWindowLongPtr(hwnd, windowStyle, new IntPtr(normalStyle & ~bordered));

        // Windows 11: скругление углов и отключение белой DWM-рамки.
        var cornerPreference = 2; // DWMWCP_ROUND
        DwmSetWindowAttribute(hwnd, 33, ref cornerPreference, sizeof(int));
        var darkMode = 1;
        DwmSetWindowAttribute(hwnd, 20, ref darkMode, sizeof(int));
        var noBorder = unchecked((int)0xFFFFFFFE); // DWMWA_COLOR_NONE
        DwmSetWindowAttribute(hwnd, 34, ref noBorder, sizeof(int));
        SetWindowPos(hwnd, IntPtr.Zero, 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0004 | 0x0010 | 0x0020);
    }

    private const int WmNcLButtonDown = 0x00A1;
    private static readonly IntPtr HtCaption = new(2);

    [DllImport("user32.dll")]
    private static extern bool ReleaseCapture();

    [DllImport("user32.dll")]
    private static extern bool ShowWindow(IntPtr hWnd, int command);

    [DllImport("user32.dll")]
    private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
    private static extern IntPtr GetWindowLongPtr(IntPtr hWnd, int index);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")]
    private static extern IntPtr SetWindowLongPtr(IntPtr hWnd, int index, IntPtr value);

    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(IntPtr hWnd, IntPtr insertAfter,
        int x, int y, int width, int height, uint flags);

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);
}
