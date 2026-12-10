using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Reflection;
using System.Runtime.InteropServices;

namespace SysTempControl;

/// <summary>
/// Рендерит иконку трея 32×32: скруглённый квадрат, цвет — по градиенту
/// голубой → зелёный → жёлтый → оранжевый → красный, поверх — температура.
/// </summary>
public static class IconRenderer
{
    public const int IconSize = 32;

    private static readonly Color[] GradientColors =
    {
        Color.FromArgb(41, 182, 246), // голубой
        Color.FromArgb(102, 187, 106), // зелёный
        Color.FromArgb(255, 213, 79),  // жёлтый
        Color.FromArgb(255, 138, 60),  // оранжевый
        Color.FromArgb(239, 83, 80)    // красный
    };

    private static readonly Color UnknownColor = Color.FromArgb(117, 117, 117);

    private static readonly PrivateFontCollection PrivateFonts = new();
    private static FontFamily? _orbitron;
    private const int FontSizeCacheLimit = 32;
    private static readonly Dictionary<string, float> FontSizes = new(StringComparer.Ordinal);

    /// <summary>Orbitron из встроенного ресурса; если не найден — Segoe UI.</summary>
    public static FontFamily DigitsFont
    {
        get
        {
            if (_orbitron != null) return _orbitron;
            try
            {
                var asm = Assembly.GetExecutingAssembly();
                var resourceName = asm.GetManifestResourceNames()
                    .First(n => n.EndsWith("Orbitron-Bold.ttf", StringComparison.OrdinalIgnoreCase));
                using var stream = asm.GetManifestResourceStream(resourceName)!;
                var data = new byte[stream.Length];
                stream.ReadExactly(data);
                var ptr = Marshal.AllocCoTaskMem(data.Length);
                Marshal.Copy(data, 0, ptr, data.Length);
                PrivateFonts.AddMemoryFont(ptr, data.Length);
                _orbitron = PrivateFonts.Families[^1];
            }
            catch
            {
                _orbitron = new FontFamily("Segoe UI");
            }
            return _orbitron;
        }
    }

    public static Color ColorFor(float? temperature, float[] thresholds)
    {
        if (temperature is not { } t || !float.IsFinite(t) || thresholds.Length != GradientColors.Length)
            return UnknownColor;

        if (t <= thresholds[0]) return GradientColors[0];
        if (t >= thresholds[^1]) return GradientColors[^1];

        for (var i = 0; i < thresholds.Length - 1; i++)
        {
            if (t <= thresholds[i + 1])
            {
                var f = (t - thresholds[i]) / (thresholds[i + 1] - thresholds[i]);
                return Lerp(GradientColors[i], GradientColors[i + 1], f);
            }
        }
        return GradientColors[^1];
    }

    internal static string TemperatureLabel(float? temperature) =>
        temperature is { } value && float.IsFinite(value) ? ((int)MathF.Round(value)).ToString() : "--";

    public static Bitmap RenderBitmap(float? temperature, Color backColor) =>
        RenderBitmap(TemperatureLabel(temperature), backColor);

    internal static Bitmap RenderBitmap(string text, Color backColor)
    {
        var bmp = new Bitmap(IconSize, IconSize);
        using var g = Graphics.FromImage(bmp);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;

        // Фон почти без отступов — больше места под цифры
        using (var path = RoundedRectanglePath.Create(new Rectangle(0, 0, IconSize, IconSize), 8))
        using (var brush = new SolidBrush(backColor))
            g.FillPath(brush, path);

        // Чёрный текст читается на всём градиенте
        var textColor = Color.FromArgb(20, 20, 20);

        using var format = new StringFormat(StringFormatFlags.NoWrap)
        {
            Alignment = StringAlignment.Center,
            LineAlignment = StringAlignment.Center
        };
        using var font = CreateFittedFont(g, text);
        using var textBrush = new SolidBrush(textColor);
        g.DrawString(text, font, textBrush, new RectangleF(0, 0, IconSize, IconSize), format);
        return bmp;
    }

    private static Font CreateFittedFont(Graphics graphics, string text)
    {
        lock (FontSizes)
        {
            if (FontSizes.TryGetValue(text, out var cachedSize))
                return new Font(DigitsFont, cachedSize, FontStyle.Bold, GraphicsUnit.Pixel);

            using var noWrap = new StringFormat(StringFormatFlags.NoWrap);
            for (var size = 30f; ; size -= 0.5f)
            {
                var font = new Font(DigitsFont, size, FontStyle.Bold, GraphicsUnit.Pixel);
                var measured = graphics.MeasureString(text, font, PointF.Empty, noWrap);
                if ((measured.Width <= IconSize - 1 && measured.Height <= IconSize - 2) || size <= 8f)
                {
                    if (FontSizes.Count >= FontSizeCacheLimit)
                        FontSizes.Clear();
                    FontSizes.Add(text, size);
                    return font;
                }
                font.Dispose();
            }
        }
    }

    internal static Icon CreateOwnedIcon(Bitmap bitmap)
    {
        var handle = bitmap.GetHicon();
        try
        {
            using var wrapper = Icon.FromHandle(handle);
            return (Icon)wrapper.Clone();
        }
        finally
        {
            DestroyIcon(handle);
        }
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool DestroyIcon(IntPtr handle);

    private static Color Lerp(Color a, Color b, float f) => Color.FromArgb(
        (int)(a.R + (b.R - a.R) * f),
        (int)(a.G + (b.G - a.G) * f),
        (int)(a.B + (b.B - a.B) * f));

    /// <summary>Статичная иконка-градусник для режима виджета.</summary>
    public static Bitmap RenderThermometer()
    {
        var bmp = new Bitmap(IconSize, IconSize);
        using var g = Graphics.FromImage(bmp);
        g.SmoothingMode = SmoothingMode.AntiAlias;

        var body = Color.FromArgb(235, 235, 235);
        var mercury = Color.FromArgb(239, 83, 80);

        // Колба
        using (var brush = new SolidBrush(body))
            g.FillEllipse(brush, 9, 20, 14, 14);
        // Стеклянная трубка
        using (var brush = new SolidBrush(body))
        using (var path = RoundedRectanglePath.Create(new Rectangle(12, 3, 8, 24), 4))
            g.FillPath(brush, path);
        // «Ртуть» в колбе
        using (var brush = new SolidBrush(mercury))
            g.FillEllipse(brush, 12, 23, 8, 8);
        // Столбик «ртути»
        using (var brush = new SolidBrush(mercury))
            g.FillRectangle(brush, 14, 10, 4, 16);

        return bmp;
    }

    /// <summary>Отладка: сохраняет образцы иконок по градиенту в PNG рядом с exe.</summary>
    public static void SaveSamples(string directory)
    {
        File.WriteAllLines(Path.Combine(directory, "font-debug.txt"),
            Assembly.GetExecutingAssembly().GetManifestResourceNames()
                .Concat(new[] { "FONT=" + DigitsFont.Name }));
        var thresholds = new float[] { 40, 55, 70, 82, 95 };
        foreach (var temp in new float?[] { 30, 45, 62, 75, 88, 98, null })
        {
            var color = ColorFor(temp, thresholds);
            using var bmp = RenderBitmap(temp, color);
            bmp.Save(Path.Combine(directory, $"icon-sample-{(temp?.ToString() ?? "null")}.png"));
        }
    }
}

internal readonly record struct IconVisual(string Label, int Argb)
{
    internal static IconVisual From(float? temperature, float[] thresholds) => new(
        IconRenderer.TemperatureLabel(temperature), IconRenderer.ColorFor(temperature, thresholds).ToArgb());
}
