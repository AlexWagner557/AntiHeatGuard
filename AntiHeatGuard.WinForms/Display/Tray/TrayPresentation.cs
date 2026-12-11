namespace SysTempControl;

public enum DisplayMode
{
    Tray,
    Widget,
    TrayAndWidget
}

internal static class TrayPresentation
{
    private const int TooltipLimit = 127;

    internal static DisplayMode ParseMode(string? value) => value?.ToLowerInvariant() switch
    {
        "widget" => DisplayMode.Widget,
        "trayandwidget" => DisplayMode.TrayAndWidget,
        _ => DisplayMode.Tray
    };

    internal static bool ShowsWidget(DisplayMode mode) => mode != DisplayMode.Tray;

    internal static IDisplayRow[] SensorIcons(DisplayMode mode, IReadOnlyList<IDisplayRow> rows)
    {
        if (mode == DisplayMode.Widget || rows.Count == 0) return [];
        var enabled = rows.Where(row => row.Enabled).ToArray();
        return enabled.Length == 0 ? [rows[0]] : enabled;
    }

    internal static IReadOnlyList<IDisplayRow> WidgetRows(IReadOnlyList<IDisplayRow> rows)
    {
        var selected = rows.Where(row => row.Enabled).ToArray();
        return selected.Length == 0 ? rows : selected;
    }

    internal static string LimitTooltip(string text)
    {
        if (text.Length <= TooltipLimit) return text;
        var length = char.IsHighSurrogate(text[TooltipLimit - 1]) && char.IsLowSurrogate(text[TooltipLimit])
            ? TooltipLimit - 1 : TooltipLimit;
        return text[..length];
    }

    internal static string ThermometerText(IReadOnlyList<IDisplayRow> rows)
    {
        if (rows.Count == 0) return "Anti Heat Guard";
        var text = string.Join("  ", rows.Select(row => $"{row.ShortName} {row.ValueText}"));
        return LimitTooltip(text);
    }
}
