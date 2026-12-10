using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;

namespace AntiHeatGuard.WinUI;

/// <summary>
/// Иконка трея 32×32, как в WinForms-версии: скруглённый квадрат с цветом
/// по температурному градиенту и числом шрифтом Orbitron.
/// </summary>
internal static class TrayIconRenderer
{
    private const int Size = 32;

    private static readonly Color[] GradientColors =
    [
        Color.FromArgb(41, 182, 246),
        Color.FromArgb(102, 187, 106),
        Color.FromArgb(255, 213, 79),
        Color.FromArgb(255, 138, 60),
        Color.FromArgb(239, 83, 80)
    ];

    private static readonly Color UnknownColor = Color.FromArgb(117, 117, 117);

    private static readonly PrivateFontCollection PrivateFonts = new();
    private static FontFamily? _orbitron;

    private static FontFamily DigitsFont
    {
        get
        {
            if (_orbitron is not null) return _orbitron;
            try
            {
                var path = Path.Combine(AppContext.BaseDirectory, "Assets", "Orbitron-Bold.ttf");
                if (!File.Exists(path)) throw new FileNotFoundException(path);
                PrivateFonts.AddFontFile(path);
                _orbitron = PrivateFonts.Families[^1];
            }
            catch
            {
                _orbitron = new FontFamily("Segoe UI");
            }
            return _orbitron;
        }
    }

    internal static Color ColorFor(float? temperature, float[] thresholds)
    {
        if (temperature is not { } t || !float.IsFinite(t) || thresholds.Length != GradientColors.Length)
            return UnknownColor;

        if (t <= thresholds[0]) return GradientColors[0];
        if (t >= thresholds[^1]) return GradientColors[^1];
        for (var i = 0; i < thresholds.Length - 1; i++)
        {
            if (t <= thresholds[i + 1])
            {
                var fraction = (t - thresholds[i]) / (thresholds[i + 1] - thresholds[i]);
                return Lerp(GradientColors[i], GradientColors[i + 1], fraction);
            }
        }
        return GradientColors[^1];
    }

    internal static RenderedIcon Create(string label, Color color)
    {
        var bitmap = new Bitmap(Size, Size);
        using (var graphics = Graphics.FromImage(bitmap))
        {
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            graphics.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            using var path = RoundedRect(new Rectangle(0, 0, Size, Size), 7);
            using var back = new SolidBrush(color);
            graphics.FillPath(back, path);

            using var font = new Font(DigitsFont, label.Length > 2 ? 11f : 14f,
                FontStyle.Bold, GraphicsUnit.Pixel);
            using var format = new StringFormat
            {
                Alignment = StringAlignment.Center,
                LineAlignment = StringAlignment.Center
            };
            graphics.DrawString(label, font, Brushes.Black,
                new RectangleF(0, 0, Size, Size), format);
        }
        return new RenderedIcon(bitmap);
    }

    /// <summary>Статичная иконка-градусник для режима с видимым виджетом.</summary>
    internal static RenderedIcon CreateThermometer()
    {
        var bitmap = new Bitmap(Size, Size);
        using (var graphics = Graphics.FromImage(bitmap))
        {
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            var body = Color.FromArgb(235, 235, 235);
            var mercury = Color.FromArgb(239, 83, 80);

            using (var brush = new SolidBrush(body))
                graphics.FillEllipse(brush, 9, 20, 14, 14);
            using (var brush = new SolidBrush(body))
            using (var path = RoundedRect(new Rectangle(12, 3, 8, 24), 4))
                graphics.FillPath(brush, path);
            using (var brush = new SolidBrush(mercury))
                graphics.FillEllipse(brush, 12, 23, 8, 8);
            using (var brush = new SolidBrush(mercury))
                graphics.FillRectangle(brush, 14, 10, 4, 16);
        }
        return new RenderedIcon(bitmap);
    }

    private static GraphicsPath RoundedRect(Rectangle bounds, int radius)
    {
        var path = new GraphicsPath();
        var diameter = radius * 2;
        path.AddArc(bounds.Left, bounds.Top, diameter, diameter, 180, 90);
        path.AddArc(bounds.Right - diameter, bounds.Top, diameter, diameter, 270, 90);
        path.AddArc(bounds.Right - diameter, bounds.Bottom - diameter, diameter, diameter, 0, 90);
        path.AddArc(bounds.Left, bounds.Bottom - diameter, diameter, diameter, 90, 90);
        path.CloseFigure();
        return path;
    }

    private static Color Lerp(Color from, Color to, float fraction) => Color.FromArgb(
        (int)(from.R + (to.R - from.R) * fraction),
        (int)(from.G + (to.G - from.G) * fraction),
        (int)(from.B + (to.B - from.B) * fraction));
}

/// <summary>Иконка с корректным освобождением HICON (Icon.FromHandle его не освобождает).</summary>
internal sealed class RenderedIcon : IDisposable
{
    private readonly IntPtr _handle;

    internal RenderedIcon(Bitmap bitmap)
    {
        _handle = bitmap.GetHicon();
        Icon = Icon.FromHandle(_handle);
        bitmap.Dispose();
    }

    internal Icon Icon { get; }

    public void Dispose()
    {
        Icon.Dispose();
        DestroyIcon(_handle);
    }

    [DllImport("user32.dll")]
    private static extern bool DestroyIcon(IntPtr handle);
}
