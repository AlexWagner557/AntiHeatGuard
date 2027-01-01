using Microsoft.UI.Dispatching;
using System.Runtime.InteropServices;
using System.Drawing;
using Windows.Graphics;

namespace AntiHeatGuard.WinUI;

/// <summary>Восстановление обоих виджетов при изменении конфигурации рабочего стола.</summary>
internal sealed class WidgetPlacement : IDisposable
{
    private readonly SubclassProc _windowProc;
    private readonly Action<string> _log;
    private readonly DispatcherQueueTimer _settled;
    private readonly List<WidgetWindow> _windows = new(2);

    internal WidgetPlacement(DispatcherQueue dispatcher, Action<string> log)
    {
        _log = log;
        _windowProc = OnWindowMessage;
        // При смене HDMI Windows сообщает об удалении, изменении DPI и рабочей области серией событий.
        _settled = dispatcher.CreateTimer();
        _settled.IsRepeating = false;
        _settled.Interval = TimeSpan.FromMilliseconds(250);
        _settled.Tick += OnDisplaysSettled;
    }

    internal void Register(WidgetWindow window, nint hwnd)
    {
        _windows.Add(window);
        if (!SetWindowSubclass(hwnd, _windowProc, 1, 0))
            _log("Не удалось подключить обработчик смены экрана.");
    }

    internal void Unregister(WidgetWindow window, nint hwnd)
    {
        RemoveWindowSubclass(hwnd, _windowProc, 1);
        _windows.Remove(window);
    }

    private nint OnWindowMessage(nint hwnd, uint message, nuint wParam, nint lParam, nuint id, nuint data)
    {
        const uint displayChanged = 0x007E, dpiChanged = 0x02E0, settingsChanged = 0x001A;
        const uint setWorkArea = 0x002F;
        if (message is displayChanged or dpiChanged || (message == settingsChanged && wParam == setWorkArea))
            _settled.Start();
        return DefSubclassProc(hwnd, message, wParam, lParam);
    }

    private void OnDisplaysSettled(DispatcherQueueTimer sender, object args)
    {
        _log("Изменилась конфигурация экранов. Проверяю расположение виджетов.");
        foreach (var window in _windows)
            window.CheckDisplay();
    }

    internal bool KeepVisible(WidgetWindow window, int width, int height)
    {
        var appWindow = window.AppWindow;
        var work = window.WorkArea();
        if (work.Width <= 0 || work.Height <= 0) return false;

        var position = appWindow.Position;
        var target = new Rectangle(position.X, position.Y, width, height);
        if (work.Contains(target)) return true;

        var other = _windows.Find(w => w != window && w.ShowRequested && w.AppWindow.IsVisible);
        var occupied = Rectangle.Empty;
        if (other is not null)
        {
            var origin = other.AppWindow.Position;
            var size = other.AppWindow.Size;
            occupied = new Rectangle(origin.X, origin.Y, size.Width, size.Height);
        }

        var point = Fit(target, work, occupied);
        if (point.X != position.X || point.Y != position.Y)
        {
            appWindow.Move(new PointInt32(point.X, point.Y));
            _log($"Виджет перемещён с ({position.X}, {position.Y}) на ({point.X}, {point.Y}). Рабочая область {work}.");
        }
        return true;
    }

    internal static Point Fit(Rectangle target, Rectangle work, Rectangle occupied)
    {
        // Если виджет шире экрана, оставляем доступным для перетаскивания его начало.
        var right = Math.Max(work.Left, work.Right - target.Width);
        var bottom = Math.Max(work.Top, work.Bottom - target.Height);
        target.X = Math.Clamp(target.X, work.Left, right);
        target.Y = Math.Clamp(target.Y, work.Top, bottom);
        if (occupied.IsEmpty || !target.IntersectsWith(occupied)) return target.Location;

        // Два окна с отключённого экрана могут попасть в один угол.
        var clamped = target.Location;
        foreach (var corner in new[] { work.Location, new Point(right, work.Top),
                     new Point(work.Left, bottom), new Point(right, bottom) })
        {
            target.Location = corner;
            if (!target.IntersectsWith(occupied)) return corner;
        }
        return clamped;
    }

    public void Dispose()
    {
        _settled.Stop();
        _settled.Tick -= OnDisplaysSettled;
    }

    private delegate nint SubclassProc(nint hwnd, uint message, nuint wParam, nint lParam, nuint id, nuint data);

    [DllImport("comctl32.dll", ExactSpelling = true)]
    private static extern bool SetWindowSubclass(nint hwnd, SubclassProc proc, nuint id, nuint data);

    [DllImport("comctl32.dll", ExactSpelling = true)]
    private static extern bool RemoveWindowSubclass(nint hwnd, SubclassProc proc, nuint id);

    [DllImport("comctl32.dll", ExactSpelling = true)]
    private static extern nint DefSubclassProc(nint hwnd, uint message, nuint wParam, nint lParam);
}
