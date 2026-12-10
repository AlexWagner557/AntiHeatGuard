using System.Runtime.InteropServices;

namespace SysTempControl;

internal static class WidgetWindow
{
    private const uint NoMoveOrSizeOrActivate = 0x0001 | 0x0002 | 0x0010;
    internal const int NoActivate = 0x08000000;

    internal static void SetOrder(Form form, bool topMost)
    {
        if (form.IsHandleCreated && form.Visible)
            SetWindowPos(form.Handle, new IntPtr(topMost ? -1 : 1), 0, 0, 0, 0, NoMoveOrSizeOrActivate);
    }

    internal static Point ResolveLocation(Point? saved, Size size, Rectangle primary, IEnumerable<Rectangle> screens)
    {
        if (saved is { } point && point != new Point(-1, -1))
        {
            var windowBounds = new Rectangle(point, size);
            foreach (var area in screens)
            {
                var visible = Rectangle.Intersect(area, windowBounds);
                if (visible.Width >= Math.Min(24, size.Width) && visible.Height >= Math.Min(24, size.Height))
                    return point;
            }
        }

        return new Point(Math.Max(primary.Left, primary.Right - size.Width - 24), primary.Top + 24);
    }

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWindowPos(IntPtr window, IntPtr insertAfter, int x, int y,
        int width, int height, uint flags);
}
