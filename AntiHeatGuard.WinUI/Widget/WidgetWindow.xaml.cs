using Microsoft.UI.Input;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using SysTempControl;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Runtime.InteropServices;
using Windows.Graphics;

namespace AntiHeatGuard.WinUI;

/// <summary>Безрамочное окно виджета: Win32-lifecycle, позиция и размер; показания принадлежат ViewModel.</summary>
public sealed partial class WidgetWindow : Window
{
    private const int FullWidth = 300;
    private readonly bool _resources;
    private const int SurfaceCornerRadius = 8;

    private readonly IntPtr _hwnd;
    private readonly AppWindow _appWindow;
    private readonly UiStallMonitor _uiDiagnostics;
    private readonly OverlappedPresenter _presenter;
    private readonly InputNonClientPointerSource _input;
    private readonly DispatcherTimer _resizeTimer = new() { Interval = TimeSpan.FromMilliseconds(50) };
    private AppSettings? _settings;
    private string? _style;
    private bool? _shadow;
    private (bool Transparent, bool AccentOnly, string Accent)? _appearance;
    private readonly WidgetPlacement _placement = ((App)Application.Current).WidgetPlacement;
    private bool _checkPosition;
    private bool _allowClose;

    internal event Action? CloseRequested;
    internal event Action? PositionChanged;
    internal event Action? MoveFinished;
    internal bool ShowRequested { get; private set; }
    internal bool IsMoving { get; private set; }

    internal WidgetWindow(IEnumerable<IDisplayRow> sources, UiStallMonitor uiDiagnostics, bool resources = false)
    {
        _resources = resources;
        _uiDiagnostics = uiDiagnostics;
        ViewModel = new WidgetViewModel(sources);
        InitializeComponent();
        Root.DataContext = ViewModel;
        HorizontalItems.ItemTemplateSelector = new HorizontalTemplateSelector(
            (DataTemplate)WidgetContent.Resources["ReadingTemplate"],
            (DataTemplate)WidgetContent.Resources["NetworkTemplate"]);
        if (resources) Title = Loc.T("ui.resources");

        _hwnd = WinRT.Interop.WindowNative.GetWindowHandle(this);
        var id = Microsoft.UI.Win32Interop.GetWindowIdFromWindow(_hwnd);
        _appWindow = AppWindow.GetFromWindowId(id);
        _presenter = (OverlappedPresenter)_appWindow.Presenter;
        _presenter.SetBorderAndTitleBar(false, false);
        _presenter.IsResizable = false;
        _presenter.IsMaximizable = false;
        _presenter.IsMinimizable = false;
        _input = InputNonClientPointerSource.GetForWindowId(id);
        _input.EnteredMoveSize += OnMoveStarted;
        _input.ExitedMoveSize += OnMoveFinished;
        _appWindow.Closing += OnAppWindowClosing;
        _appWindow.Changed += OnAppWindowChanged;
        _resizeTimer.Tick += OnResizeRequested;
        ViewModel.Rows.CollectionChanged += OnRowsChanged;
        ViewModel.PropertyChanged += OnViewModelPropertyChanged;
        foreach (var row in ViewModel.Rows) row.PropertyChanged += OnRowPropertyChanged;
        Root.Loaded += OnResizeRequested;
        _placement.Register(this, _hwnd);
    }

    public WidgetViewModel ViewModel { get; }

    internal void ReplaceSources(IEnumerable<IDisplayRow> sources)
    {
        ViewModel.ReplaceSources(sources);
        RequestResize();
    }

    internal void ApplySettings(AppSettings settings, bool restorePosition = false)
    {
        using var scope = _uiDiagnostics.Measure("Widget.ApplySettings");
        if (_settings is null || restorePosition)
        {
            _checkPosition = true;
            RestorePosition(settings);
        }
        _settings = settings;

        if (_presenter.IsAlwaysOnTop != settings.WidgetTopMost)
            _presenter.IsAlwaysOnTop = settings.WidgetTopMost;
        if (_shadow != settings.WidgetShadow)
        {
            _shadow = settings.WidgetShadow;
            ConfigureWindow(_hwnd, settings.WidgetShadow);
        }

        var appearance = (settings.UiTransparency, settings.UiAccentOnly, settings.UiAccent);
        if (_appearance != appearance)
        {
            _appearance = appearance;
            SystemBackdrop = settings.UiTransparency ? AcrylicAppearance.CreateBackdrop(settings) : null;
            SurfaceBorder.Background = settings.UiTransparency
                ? new SolidColorBrush(Microsoft.UI.Colors.Transparent)
                : new SolidColorBrush(Windows.UI.Color.FromArgb(242, 31, 31, 31));
        }

        ViewModel.SetOrder(_resources ? settings.ResourceOrder : settings.TemperatureOrder);
        var style = _resources ? settings.ResourcesStyle : settings.WidgetStyle;
        if (_style == style)
        {
            if (restorePosition) ResizeToContent();
            return;
        }
        _style = style;
        HorizontalItems.ItemsSource = null;
        VerticalItems.ItemsSource = null;
        ViewModel.SetLayout(style);
        if (_resources && ViewModel.IsVertical)
        {
            var template = ViewModel.Layout == WidgetLayout.Full ? "ResourceTemplate" : "ReadingTemplate";
            VerticalItems.ItemTemplate = (DataTemplate)WidgetContent.Resources[template];
        }
        var activeItems = ViewModel.IsHorizontal ? HorizontalItems : VerticalItems;
        activeItems.ItemsSource = ViewModel.Rows;
        WidgetContent.Padding = ViewModel.IsHorizontal
            ? new Thickness(10, 4, 10, 4)
            : new Thickness(12, 8, 12, 8);
        ResizeToContent();
    }

    internal void ShowWidget()
    {
        using var scope = _uiDiagnostics.Measure("Widget.Show");
        ShowRequested = true;
        _checkPosition = true;
        if (ViewModel.Rows.Count == 0) return;
        _appWindow.Show(activateWindow: false);
        UpdateDragRegion();
        ResizeToContent();
    }

    internal void HideWidget()
    {
        if (!ShowRequested) return;
        ShowRequested = false;
        _resizeTimer.Stop();
        // Сохраняем оболочку окна, отписываем строки от показаний до следующего показа.
        ViewModel.ReplaceSources([]);
        _appWindow.Hide();
        ShowWindow(_hwnd, 0); // SW_HIDE: AppWindow.Hide не всегда скрывает отменённое WM_CLOSE.
    }

    internal void CloseForExit()
    {
        if (_allowClose) return;
        // Позицию сохраняет завершение перемещения. При импорте здесь уже новая конфигурация.
        _allowClose = true;
        _placement.Unregister(this, _hwnd);
        _input.EnteredMoveSize -= OnMoveStarted;
        _input.ExitedMoveSize -= OnMoveFinished;
        _appWindow.Closing -= OnAppWindowClosing;
        _appWindow.Changed -= OnAppWindowChanged;
        _resizeTimer.Stop();
        _resizeTimer.Tick -= OnResizeRequested;
        Root.Loaded -= OnResizeRequested;
        ViewModel.Rows.CollectionChanged -= OnRowsChanged;
        ViewModel.PropertyChanged -= OnViewModelPropertyChanged;
        foreach (var row in ViewModel.Rows) row.PropertyChanged -= OnRowPropertyChanged;
        HorizontalItems.ItemsSource = null;
        VerticalItems.ItemsSource = null;
        Root.DataContext = null;
        ViewModel.Dispose();
        Close();
    }

    private void OnRowsChanged(object? sender, NotifyCollectionChangedEventArgs args)
    {
        if (args.OldItems is not null)
            foreach (WidgetRowViewModel row in args.OldItems) row.PropertyChanged -= OnRowPropertyChanged;
        if (args.NewItems is not null)
            foreach (WidgetRowViewModel row in args.NewItems) row.PropertyChanged += OnRowPropertyChanged;
        RequestResize();
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (args.PropertyName == nameof(WidgetViewModel.Layout)) RequestResize();
    }

    private void OnRowPropertyChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (ViewModel.Layout == WidgetLayout.Full) return;
        if (args.PropertyName == nameof(WidgetRowViewModel.ShortName)
            || (!_resources && ViewModel.Layout == WidgetLayout.CompactVertical
                && args.PropertyName == nameof(WidgetRowViewModel.CompactValueText)))
            RequestResize();
    }

    private sealed class HorizontalTemplateSelector(DataTemplate numbers, DataTemplate graph) : DataTemplateSelector
    {
        protected override DataTemplate SelectTemplateCore(object item) =>
            item is WidgetRowViewModel { ShowGraph: true } ? graph : numbers;

        protected override DataTemplate SelectTemplateCore(object item, DependencyObject container) =>
            SelectTemplateCore(item);
    }

    private void OnResizeRequested(object? sender, object? args) => ResizeToContent();

    private void RequestResize()
    {
        if (!ShowRequested || _allowClose || IsMoving || _resizeTimer.IsEnabled) return;
        _resizeTimer.Start();
    }

    private void OnAppWindowChanged(AppWindow sender, AppWindowChangedEventArgs args)
    {
        if (!args.DidSizeChange) return;
        UpdateDragRegion();
        if (_shadow == false) UpdateWindowRegion();
    }

    private void UpdateDragRegion()
    {
        // Вся поверхность виджета доступна для системного перетаскивания.
        var size = _appWindow.ClientSize;
        _input.SetRegionRects(NonClientRegionKind.Caption,
            [new RectInt32(0, 0, size.Width, size.Height)]);
    }

    private void OnMoveStarted(InputNonClientPointerSource sender, EnteredMoveSizeEventArgs args)
    {
        IsMoving = true;
        _resizeTimer.Stop();
    }

    private void OnMoveFinished(InputNonClientPointerSource sender, ExitedMoveSizeEventArgs args)
    {
        IsMoving = false;
        CheckDisplay();
        MoveFinished?.Invoke();
    }

    internal void CheckDisplay()
    {
        if (_allowClose || !ShowRequested) return;
        // Во время перетаскивания и при пустом списке проверку выполнит следующая раскладка.
        _checkPosition = true;
        ResizeToContent();
    }

    private void SavePosition()
    {
        if (_settings is null) return;
        var position = _appWindow.Position;
        if (_resources)
        {
            if (_settings.ResourcesLeft == position.X && _settings.ResourcesTop == position.Y) return;
            _settings.ResourcesLeft = position.X;
            _settings.ResourcesTop = position.Y;
        }
        else
        {
            if (_settings.WidgetLeft == position.X && _settings.WidgetTop == position.Y) return;
            _settings.WidgetLeft = position.X;
            _settings.WidgetTop = position.Y;
        }
        PositionChanged?.Invoke();
    }

    private void OnAppWindowClosing(AppWindow sender, AppWindowClosingEventArgs args)
    {
        if (_allowClose) return;
        args.Cancel = true;
        DispatcherQueue.TryEnqueue(() =>
        {
            if (!_allowClose && ShowRequested) CloseRequested?.Invoke();
        });
    }

    private void ResizeToContent()
    {
        _resizeTimer.Stop();
        if (!ShowRequested || _allowClose || IsMoving) return;
        if (ViewModel.Rows.Count == 0)
        {
            if (_appWindow.IsVisible) _appWindow.Hide();
            return;
        }
        // Windows может свернуть окна отключённого монитора. Возвращаем только запрошенное окно со строками.
        if (_checkPosition && _presenter.State == OverlappedPresenterState.Minimized)
            _presenter.Restore(false);
        if (!_appWindow.IsVisible) _appWindow.Show(activateWindow: false);
        using var scope = _uiDiagnostics.Measure("Widget.ResizeToContent");
        var scale = Root.XamlRoot?.RasterizationScale ?? 1.0;
        int width;
        int height;
        if (ViewModel.Layout == WidgetLayout.Full)
        {
            // AppWindow.Resize принимает физические пиксели: иначе при масштабе
            // Windows 125–150 % правая колонка значений обрезается.
            width = (int)Math.Ceiling(FullWidth * scale);
            height = (int)Math.Ceiling((16 + Math.Max(36, ViewModel.Rows.Sum(row => row.RowHeight))) * scale);
        }
        else
        {
            var horizontal = ViewModel.IsHorizontal;
            var items = horizontal ? HorizontalItems : VerticalItems;
            var horizontalPadding = horizontal ? 20 : 24;
            var verticalPadding = horizontal ? 8 : 16;
            var minimumHeight = horizontal ? 36 : 44;
            items.Measure(new Windows.Foundation.Size(double.PositiveInfinity, double.PositiveInfinity));
            width = Math.Max(120, (int)Math.Ceiling((items.DesiredSize.Width + horizontalPadding) * scale));
            height = Math.Max(minimumHeight,
                (int)Math.Ceiling((items.DesiredSize.Height + verticalPadding) * scale));
        }

        var current = _appWindow.Size;
        var sizeChanged = current.Width != width || current.Height != height;
        if (sizeChanged) _appWindow.Resize(new SizeInt32(width, height));
        if (!sizeChanged && !_checkPosition) return;
        if (_placement.KeepVisible(this, width, height))
        {
            _checkPosition = false;
            SavePosition();
        }
    }

    private void RestorePosition(AppSettings settings)
    {
        var scale = Root.XamlRoot?.RasterizationScale ?? 1.0;
        var width = (int)Math.Ceiling(FullWidth * scale);
        var height = (int)Math.Ceiling(240 * scale);
        _appWindow.Resize(new SizeInt32(width, height));
        var left = _resources ? settings.ResourcesLeft : settings.WidgetLeft;
        var top = _resources ? settings.ResourcesTop : settings.WidgetTop;
        if (left != -1 || top != -1)
        {
            _appWindow.Move(new PointInt32(left, top));
            return;
        }

        var work = WorkArea();
        if (work.IsEmpty) return;
        _appWindow.Move(new PointInt32(
            work.X + work.Width - width - 24 - (_resources ? width + 12 : 0),
            work.Y + work.Height - height - 24));
    }

    internal System.Drawing.Rectangle WorkArea()
    {
        // rcWork уже в координатах виртуального экрана, в том числе у мониторов слева и сверху.
        const uint nearest = 2;
        var monitor = MonitorFromWindow(_hwnd, nearest);
        var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
        if (monitor == 0 || !GetMonitorInfoW(monitor, ref info)) return System.Drawing.Rectangle.Empty;
        var work = info.Work;
        return System.Drawing.Rectangle.FromLTRB(work.Left, work.Top, work.Right, work.Bottom);
    }

    private void ConfigureWindow(IntPtr hwnd, bool shadowEnabled)
    {
        using var scope = _uiDiagnostics.Measure("Widget.ConfigureWindow");
        const int exStyle = -20;
        const long appWindow = 0x00040000;
        const long toolWindow = 0x00000080;
        var style = GetWindowLongPtr(hwnd, exStyle).ToInt64();
        SetWindowLongPtr(hwnd, exStyle, new IntPtr((style & ~appWindow) | toolWindow));

        const int windowStyle = -16;
        const long frameStyles = 0x00FF0000;
        const long popup = 0x80000000;
        var normalStyle = GetWindowLongPtr(hwnd, windowStyle).ToInt64();
        SetWindowLongPtr(hwnd, windowStyle, new IntPtr((normalStyle & ~frameStyles) | popup));

        // DWM рисует тень снаружи HWND и не требует прозрачного запаса внутри окна.
        var systemShadow = shadowEnabled;
        if (!shadowEnabled) SetWindowRgn(hwnd, IntPtr.Zero, true);
        var cornerPreference = shadowEnabled ? 2 : 1; // ROUND / DONOTROUND
        DwmSetWindowAttribute(hwnd, 33, ref cornerPreference, sizeof(int));
        const int ncRenderingPolicy = 2;
        var ncRendering = systemShadow ? 2 : 1; // DWMNCRP_ENABLED / DISABLED
        DwmSetWindowAttribute(hwnd, ncRenderingPolicy, ref ncRendering, sizeof(int));
        const int allowNcPaint = 4;
        var ncPaint = systemShadow ? 1 : 0;
        DwmSetWindowAttribute(hwnd, allowNcPaint, ref ncPaint, sizeof(int));
        var margins = new Margins { Bottom = systemShadow ? 1 : 0 };
        DwmExtendFrameIntoClientArea(hwnd, ref margins);
        var darkMode = 1;
        DwmSetWindowAttribute(hwnd, 20, ref darkMode, sizeof(int));
        var noBorder = unchecked((int)0xFFFFFFFE);
        DwmSetWindowAttribute(hwnd, 34, ref noBorder, sizeof(int));
        SetWindowPos(hwnd, IntPtr.Zero, 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0004 | 0x0010 | 0x0020);
        if (shadowEnabled) SetWindowRgn(hwnd, IntPtr.Zero, true);
        else UpdateWindowRegion();
    }

    private void UpdateWindowRegion()
    {
        using var scope = _uiDiagnostics.Measure("Widget.UpdateWindowRegion");
        if (!GetWindowRect(_hwnd, out var rect)) return;
        var scale = Root.XamlRoot?.RasterizationScale ?? 1.0;
        var diameter = Math.Max(2, (int)Math.Ceiling(SurfaceCornerRadius * 2 * scale));
        var region = CreateRoundRectRgn(0, 0,
            rect.Right - rect.Left + 1, rect.Bottom - rect.Top + 1, diameter, diameter);
        if (region == IntPtr.Zero) return;
        // После успеха HRGN принадлежит окну; освобождать его вручную нельзя.
        if (SetWindowRgn(_hwnd, region, true) == 0) DeleteObject(region);
    }

    [DllImport("user32.dll")]
    private static extern bool ShowWindow(IntPtr hWnd, int command);

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
    private static extern IntPtr GetWindowLongPtr(IntPtr hWnd, int index);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")]
    private static extern IntPtr SetWindowLongPtr(IntPtr hWnd, int index, IntPtr value);

    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(IntPtr hWnd, IntPtr insertAfter,
        int x, int y, int width, int height, uint flags);

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    [DllImport("dwmapi.dll")]
    private static extern int DwmExtendFrameIntoClientArea(IntPtr hwnd, ref Margins margins);

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr hWnd, out NativeRect rect);

    [DllImport("user32.dll")]
    private static extern int SetWindowRgn(IntPtr hWnd, IntPtr hRgn, bool redraw);

    [DllImport("gdi32.dll")]
    private static extern IntPtr CreateRoundRectRgn(
        int left, int top, int right, int bottom, int width, int height);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteObject(IntPtr hObject);

    [StructLayout(LayoutKind.Sequential)]
    private struct Margins
    {
        internal int Left;
        internal int Right;
        internal int Top;
        internal int Bottom;
    }

    [DllImport("user32.dll")]
    private static extern nint MonitorFromWindow(nint hwnd, uint flags);

    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern bool GetMonitorInfoW(nint monitor, ref MonitorInfo info);

    [StructLayout(LayoutKind.Sequential)]
    private struct MonitorInfo
    {
        internal int Size;
        internal NativeRect Monitor;
        internal NativeRect Work;
        internal int Flags;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRect
    {
        internal int Left;
        internal int Top;
        internal int Right;
        internal int Bottom;
    }
}
