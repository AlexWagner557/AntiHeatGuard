using SysTempControl;

namespace AntiHeatGuard.WinUI;

/// <summary>Создание, скрытие и закрытие виджета отделены от composition root приложения.</summary>
internal sealed class WidgetLifecycleController(
    AppSettings _settings,
    IReadOnlyList<SensorReading> _sensors,
    IReadOnlyList<FanReading> _fans,
    ISettingsStore _store)
{
    private WidgetWindow? _widget;

    internal void SetMode(string mode)
    {
        if (mode == "Tray") _widget?.HideWidget();
        else Show();
    }

    internal void ApplySettings() => _widget?.ApplySettings(_settings);

    internal void CloseForExit() => _widget?.CloseForExit();

    private void Show()
    {
        if (_widget is null)
        {
            _widget = new WidgetWindow(_sensors, _fans);
            _widget.PositionChanged += SavePosition;
            _widget.CloseRequested += () => _widget?.HideWidget();
            _widget.Closed += (_, _) => _widget = null;
            _widget.ApplySettings(_settings);
        }
        _widget.ShowWidget();
    }

    private void SavePosition() => _store.QueueSave(_settings);
}
