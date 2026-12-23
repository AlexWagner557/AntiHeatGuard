namespace SysTempControl;

internal sealed class CompactWidgetLayout
{
    internal const int Padding = 14;
    internal const int RowHeight = 26;
    internal const string Separator = "  |  ";

    internal readonly record struct TextRow(string Name, string WidthSample)
    {
        internal static TextRow From(IDisplayRow row, bool horizontal) =>
            new(row.ShortName, horizontal ? WidgetRowViewModel.HorizontalSample(row) : row.CompactValueText);
    }

    internal readonly record struct Entry(TextRow Text, PointF Name, PointF Value, PointF? After);

    private CompactWidgetLayout(Entry[] entries, Size size, bool horizontal)
    {
        Entries = entries;
        Size = size;
        Horizontal = horizontal;
    }

    internal IReadOnlyList<Entry> Entries { get; }
    internal Size Size { get; }
    internal bool Horizontal { get; }

    internal bool Matches(IReadOnlyList<IDisplayRow> rows)
    {
        if (rows.Count != Entries.Count) return false;
        for (var index = 0; index < rows.Count; index++)
        {
            if (Entries[index].Text != TextRow.From(rows[index], Horizontal))
                return false;
        }
        return true;
    }

    internal static CompactWidgetLayout Measure(
        IReadOnlyList<TextRow> rows, bool horizontal, Func<string, bool, float> measure)
    {
        var entries = new Entry[rows.Count];
        float x = Padding, widest = 0;
        var gap = horizontal && rows.Count > 1 ? measure(Separator, false) : 0;
        for (var index = 0; index < rows.Count; index++)
        {
            var row = rows[index];
            var y = horizontal ? 5 : 5 + index * RowHeight;
            var valueX = x + measure(row.Name + " ", false);
            var right = valueX + measure(row.WidthSample, true);
            var hasSeparator = horizontal && index + 1 < rows.Count;
            PointF? separator = hasSeparator ? new(right, y) : null;
            entries[index] = new(row, new(x, y), new(horizontal ? right : valueX, y - 1), separator);
            widest = Math.Max(widest, right);
            x = horizontal ? right + gap : Padding;
        }

        var width = (int)Math.Ceiling(widest + Padding);
        var height = horizontal ? RowHeight + 10 : Math.Max(1, rows.Count) * RowHeight + 10;
        return new(entries, new Size(Math.Max(80, width), height), horizontal);
    }
}
