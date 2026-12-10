namespace SysTempControl;

internal sealed class TrayIconController : IDisposable
{
    private readonly Dictionary<IDisplayRow, RowIcon> _rowIcons = [];
    private NotifyIcon? _thermometer;
    private ContextMenuStrip? _menu;

    internal void SetMenu(ContextMenuStrip menu)
    {
        _menu = menu;
        foreach (var entry in _rowIcons.Values)
            entry.NotifyIcon.ContextMenuStrip = menu;
        if (_thermometer is not null)
            _thermometer.ContextMenuStrip = menu;
    }

    internal void Sync(DisplayMode mode, IReadOnlyList<IDisplayRow> rows)
    {
        var wanted = TrayPresentation.SensorIcons(mode, rows);
        var wantedSet = wanted.ToHashSet();
        foreach (var row in _rowIcons.Keys.Where(row => !wantedSet.Contains(row)).ToArray())
        {
            _rowIcons[row].Dispose();
            _rowIcons.Remove(row);
        }

        foreach (var row in wanted)
        {
            if (!_rowIcons.ContainsKey(row))
                _rowIcons.Add(row, new RowIcon(_menu));
        }

        if (wanted.Length == 0)
            EnsureThermometer();
        else
            RemoveThermometer();
    }

    internal void Refresh(IReadOnlyList<IDisplayRow> visible)
    {
        foreach (var (row, entry) in _rowIcons)
            entry.Refresh(row);

        if (_thermometer is not null)
            SetTooltip(_thermometer, TrayPresentation.ThermometerText(visible));
    }

    private void EnsureThermometer()
    {
        if (_thermometer is not null) return;

        var image = LoadAppIcon();
        var icon = new NotifyIcon();
        try
        {
            icon.ContextMenuStrip = _menu;
            icon.Text = "Anti Heat Guard";
            icon.Icon = image;
            icon.Visible = true;
            _thermometer = icon;
        }
        catch
        {
            icon.Dispose();
            image.Dispose();
            throw;
        }
    }

    private void RemoveThermometer()
    {
        if (_thermometer is null) return;
        DisposeIcon(_thermometer);
        _thermometer = null;
    }

    /// <summary>Иконка приложения (щит с градусником) из exe; при сбое — нарисованный градусник.</summary>
    private static Icon LoadAppIcon()
    {
        try
        {
            using var extracted = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            if (extracted is not null)
                return (Icon)extracted.Clone();
        }
        catch
        {
            // Уходим на запасной вариант ниже.
        }

        using var bitmap = IconRenderer.RenderThermometer();
        return IconRenderer.CreateOwnedIcon(bitmap);
    }

    private static void SetTooltip(NotifyIcon icon, string text)
    {
        if (icon.Text != text)
            icon.Text = text;
    }

    private static void DisposeIcon(NotifyIcon icon)
    {
        var image = icon.Icon;
        icon.Dispose();
        image?.Dispose();
    }

    public void Dispose()
    {
        foreach (var entry in _rowIcons.Values)
            entry.Dispose();
        _rowIcons.Clear();
        RemoveThermometer();
    }

    private sealed class RowIcon(ContextMenuStrip? menu) : IDisposable
    {
        internal NotifyIcon NotifyIcon { get; } = new() { ContextMenuStrip = menu };
        private IconVisual? _displayed;

        internal void Refresh(IDisplayRow row)
        {
            var visual = new IconVisual(row.IconLabel,
                IconRenderer.ColorFor(row.Value, row.Thresholds).ToArgb());
            if (_displayed != visual)
            {
                using var bitmap = IconRenderer.RenderBitmap(visual.Label, Color.FromArgb(visual.Argb));
                var next = IconRenderer.CreateOwnedIcon(bitmap);
                var previous = NotifyIcon.Icon;
                try { NotifyIcon.Icon = next; }
                catch
                {
                    next.Dispose();
                    throw;
                }
                _displayed = visual;
                previous?.Dispose();
            }

            var tooltip = TrayPresentation.LimitTooltip($"{row.DisplayName}: {row.ValueText}");
            SetTooltip(NotifyIcon, tooltip);
            if (!NotifyIcon.Visible)
                NotifyIcon.Visible = true;
        }

        public void Dispose() => DisposeIcon(NotifyIcon);
    }
}
