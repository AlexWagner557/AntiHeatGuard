using System.Drawing.Drawing2D;
using System.Drawing.Text;

namespace SysTempControl;

internal sealed class WidgetRenderer : IDisposable
{
    private const int FullRowHeight = 48;
    private const int FullWidth = 270;
    private readonly Font _nameFont = new("Segoe UI", 14f, FontStyle.Regular, GraphicsUnit.Pixel);
    private readonly Font _valueFont = new(IconRenderer.DigitsFont, 18f, FontStyle.Bold, GraphicsUnit.Pixel);
    private readonly Font _compactNameFont = new("Segoe UI", 13f, FontStyle.Regular, GraphicsUnit.Pixel);
    private readonly Font _compactValueFont = new(IconRenderer.DigitsFont, 15f, FontStyle.Bold, GraphicsUnit.Pixel);
    private readonly StringFormat _noWrap = new(StringFormatFlags.NoWrap);
    private readonly StringFormat _rightAligned = new(StringFormatFlags.NoWrap) { Alignment = StringAlignment.Far };
    private readonly StringFormat _nameFormat = new(StringFormatFlags.NoWrap)
    {
        Trimming = StringTrimming.EllipsisCharacter,
        Alignment = StringAlignment.Near,
        LineAlignment = StringAlignment.Center
    };

    internal static Size FullSize(int count) => new(FullWidth, Math.Max(1, count) * FullRowHeight + 12);

    internal CompactWidgetLayout MeasureCompact(Graphics graphics, IReadOnlyList<IDisplayRow> rows, bool horizontal)
    {
        Prepare(graphics);
        return CompactWidgetLayout.Measure(rows.Select(row => CompactWidgetLayout.TextRow.From(row, horizontal)).ToArray(), horizontal,
            (text, isValue) => graphics.MeasureString(text,
                isValue ? _compactValueFont : _compactNameFont, PointF.Empty, _noWrap).Width);
    }

    internal void PaintFull(Graphics graphics, IReadOnlyList<IDisplayRow> rows, int width)
    {
        Prepare(graphics);
        using var nameBrush = new SolidBrush(Color.FromArgb(210, 210, 210));
        for (var index = 0; index < rows.Count; index++)
        {
            var row = rows[index];
            var y = 6 + index * FullRowHeight;
            var color = IconRenderer.ColorFor(row.Value, row.Thresholds);

            using (var bitmap = IconRenderer.RenderBitmap(row.IconLabel, color))
                graphics.DrawImage(bitmap, 8, y + (FullRowHeight - IconRenderer.IconSize) / 2);

            var valueText = row.ValueText;
            var valueSize = graphics.MeasureString(valueText, _valueFont);
            var nameWidth = width - 48 - 12 - valueSize.Width - 12;
            graphics.DrawString(row.DisplayName, _nameFont, nameBrush,
                new RectangleF(48, y, Math.Max(30, nameWidth), FullRowHeight), _nameFormat);

            using var valueBrush = new SolidBrush(color);
            graphics.DrawString(valueText, _valueFont, valueBrush,
                width - 12 - valueSize.Width, y + (FullRowHeight - valueSize.Height) / 2 + 2);
        }
    }

    internal void PaintCompact(Graphics graphics, IReadOnlyList<IDisplayRow> rows, CompactWidgetLayout layout)
    {
        Prepare(graphics);
        using var nameBrush = new SolidBrush(Color.FromArgb(170, 170, 170));
        for (var index = 0; index < layout.Entries.Count; index++)
        {
            var entry = layout.Entries[index];
            var row = rows[index];
            using var valueBrush = new SolidBrush(IconRenderer.ColorFor(row.Value, row.Thresholds));

            graphics.DrawString(entry.Text.Name, _compactNameFont, nameBrush, entry.Name, _noWrap);
            var text = layout.Horizontal ? row.CompactValueText : entry.Text.WidthSample;
            graphics.DrawString(text, _compactValueFont, valueBrush, entry.Value,
                layout.Horizontal ? _rightAligned : _noWrap);
            if (entry.After is { } separator)
                graphics.DrawString(CompactWidgetLayout.Separator, _compactNameFont, nameBrush, separator, _noWrap);
        }
    }

    private static void Prepare(Graphics graphics)
    {
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        graphics.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
    }

    public void Dispose()
    {
        _nameFont.Dispose();
        _valueFont.Dispose();
        _compactNameFont.Dispose();
        _compactValueFont.Dispose();
        _noWrap.Dispose();
        _rightAligned.Dispose();
        _nameFormat.Dispose();
    }
}
