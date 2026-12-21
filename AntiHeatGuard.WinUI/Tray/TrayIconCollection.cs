using H.NotifyIcon;
using H.NotifyIcon.Core;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml.Controls;
using SysTempControl;
using System.Security.Cryptography;
using System.Text;

namespace AntiHeatGuard.WinUI;

/// <summary>Синхронизирует набор иконок и подсказки отдельно от построения меню.</summary>
internal sealed class TrayIconCollection(MenuFlyout menu, UiStallMonitor uiDiagnostics) : IDisposable
{
    private static readonly TimeSpan DetailedThreshold = TimeSpan.FromMilliseconds(50);
    private readonly Dictionary<string, RowIcon> _rowIcons = [];
    private TaskbarIcon? _fallbackTray;
    private RenderedIcon? _fallbackIcon;
    private readonly DispatcherQueue _dispatcher = DispatcherQueue.GetForCurrentThread();
    private IReadOnlyList<SensorReading> _readings = [];
    private IReadOnlyList<FanReading> _fans = [];
    private int _tooltipDirty;

    internal void Update(IReadOnlyList<SensorReading> readings, IReadOnlyList<FanReading> fans, string mode)
    {
        using var scope = uiDiagnostics.Measure("TrayIcons.Update");
        if (mode == "Widget" || (readings.Count == 0 && fans.Count == 0))
        {
            if (_rowIcons.Count > 0) ClearRowIcons();
            EnsureFallbackIcon(readings, fans);
            return;
        }

        RemoveFallbackIcon();
        var rows = readings.Cast<IDisplayRow>().Concat(fans);
        var wanted = rows.Where(row => row.Enabled).ToArray();
        if (wanted.Length == 0) wanted = [rows.First()];

        var wantedByKey = wanted.ToDictionary(RowKey, row => row, StringComparer.Ordinal);
        foreach (var key in _rowIcons.Keys.Where(key => !wantedByKey.ContainsKey(key)).ToArray())
        {
            _rowIcons[key].Dispose();
            _rowIcons.Remove(key);
        }
        foreach (var (key, row) in wantedByKey)
        {
            if (!_rowIcons.TryGetValue(key, out var icon))
            {
                icon = new RowIcon(key, menu, uiDiagnostics);
                _rowIcons.Add(key, icon);
            }
            icon.Refresh(row);
        }
    }

    private void EnsureFallbackIcon(IReadOnlyList<SensorReading> readings, IReadOnlyList<FanReading> fans)
    {
        _readings = readings;
        _fans = fans;
        if (_fallbackTray is { IsCreated: true })
        {
            // Shell_NotifyIcon может ждать Проводник. Обновим текст при наведении.
            Interlocked.Exchange(ref _tooltipDirty, 1);
            return;
        }

        using var scope = uiDiagnostics.Measure("TrayFallback.Update");
        if (_fallbackTray is null)
            using (uiDiagnostics.Measure("TrayFallback.Create", DetailedThreshold))
                _fallbackTray = new TaskbarIcon
                {
                    Id = StableId("fallback"),
                    ContextFlyout = menu,
                    ContextMenuMode = ContextMenuMode.PopupMenu
                };
        if (_fallbackIcon is null)
            using (uiDiagnostics.Measure("TrayFallback.Render", DetailedThreshold))
                _fallbackIcon = TrayIconRenderer.CreateThermometer();
        if (!ReferenceEquals(_fallbackTray.Icon, _fallbackIcon.Icon))
            using (uiDiagnostics.Measure("TrayFallback.SetIcon", DetailedThreshold))
                _fallbackTray.Icon = _fallbackIcon.Icon;
        UpdateFallbackTooltip();
        using (uiDiagnostics.Measure("TrayFallback.ForceCreate", DetailedThreshold))
            _fallbackTray.ForceCreate();
        var window = _fallbackTray.TrayIcon.MessageWindow;
        window.MouseEventReceived -= OnFallbackMouse;
        window.MouseEventReceived += OnFallbackMouse;
    }

    private void OnFallbackMouse(object? sender, MessageWindow.MouseEventReceivedEventArgs args)
    {
        if (args.MouseEvent != MouseEvent.MouseMove || Interlocked.Exchange(ref _tooltipDirty, 0) == 0)
            return;

        _dispatcher.TryEnqueue(UpdateFallbackTooltip);
    }

    private void UpdateFallbackTooltip()
    {
        if (_fallbackTray is null) return;
        var rows = _readings.Cast<IDisplayRow>().Concat(_fans).Where(row => row.Enabled);
        var text = string.Join("  ", rows.Select(row => $"{row.ShortName} {row.ValueText}"));
        var tooltip = text.Length == 0 ? "Anti Heat Guard" : LimitTooltip(text);
        if (_fallbackTray.ToolTipText == tooltip) return;
        using (uiDiagnostics.Measure("TrayFallback.SetTooltip", DetailedThreshold))
            _fallbackTray.ToolTipText = tooltip;
    }

    private void RemoveFallbackIcon()
    {
        if (_fallbackTray is null && _fallbackIcon is null) return;
        using var scope = uiDiagnostics.Measure("TrayFallback.Dispose", DetailedThreshold);
        if (_fallbackTray is not null)
        {
            _fallbackTray.TrayIcon.MessageWindow.MouseEventReceived -= OnFallbackMouse;
            _fallbackTray.Dispose();
        }
        _fallbackTray = null;
        _fallbackIcon?.Dispose();
        _fallbackIcon = null;
        _readings = [];
        _fans = [];
        Interlocked.Exchange(ref _tooltipDirty, 0);
    }

    private void ClearRowIcons()
    {
        foreach (var icon in _rowIcons.Values) icon.Dispose();
        _rowIcons.Clear();
    }

    public void Dispose()
    {
        ClearRowIcons();
        RemoveFallbackIcon();
    }

    private static string RowKey(IDisplayRow row) => row switch
    {
        SensorReading sensor => $"sensor:{sensor.Id}",
        FanReading fan => $"fan:{fan.Id}",
        _ => $"row:{row.DisplayName}"
    };

    private static Guid StableId(string key) =>
        new(MD5.HashData(Encoding.UTF8.GetBytes($"AntiHeatGuard.WinUI.{key}")).AsSpan(0, 16));

    private static string LimitTooltip(string text)
    {
        const int limit = 127;
        if (text.Length <= limit) return text;
        var length = char.IsHighSurrogate(text[limit - 1]) && char.IsLowSurrogate(text[limit])
            ? limit - 1 : limit;
        return text[..length];
    }

    private sealed class RowIcon : IDisposable
    {
        private readonly TaskbarIcon _tray;
        private readonly UiStallMonitor _uiDiagnostics;
        private RenderedIcon? _icon;
        private string? _label;
        private string? _tooltip;
        private System.Drawing.Color _color;

        internal RowIcon(string key, MenuFlyout menu, UiStallMonitor uiDiagnostics)
        {
            _uiDiagnostics = uiDiagnostics;
            _tray = new TaskbarIcon
            {
                Id = StableId(key),
                ContextFlyout = menu,
                ContextMenuMode = ContextMenuMode.PopupMenu
            };
        }

        internal void Refresh(IDisplayRow row)
        {
            using var scope = _uiDiagnostics.Measure("TrayIcon.Refresh");
            var color = TrayIconRenderer.ColorFor(row.Value, row.Thresholds);
            if (_label != row.IconLabel || _color != color)
            {
                RenderedIcon next;
                using (_uiDiagnostics.Measure("TrayIcon.Render"))
                    next = TrayIconRenderer.Create(row.IconLabel, color);
                var previous = _icon;
                _icon = next;
                using (_uiDiagnostics.Measure("TrayIcon.SetIcon")) _tray.Icon = next.Icon;
                previous?.Dispose();
                _label = row.IconLabel;
                _color = color;
            }

            var tooltip = LimitTooltip($"{row.DisplayName}: {row.ValueText}");
            if (_tooltip != tooltip)
            {
                using (_uiDiagnostics.Measure("TrayIcon.SetTooltip")) _tray.ToolTipText = tooltip;
                _tooltip = tooltip;
            }
            if (!_tray.IsCreated)
                using (_uiDiagnostics.Measure("TrayIcon.ForceCreate")) _tray.ForceCreate();
        }

        public void Dispose()
        {
            _tray.Dispose();
            _icon?.Dispose();
        }
    }
}
