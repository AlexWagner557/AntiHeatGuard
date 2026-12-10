using SysTempControl;

namespace AntiHeatGuard.WinUI;

/// <summary>Создание, скрытие и закрытие виджета отделены от composition root приложения.</summary>
internal sealed class WidgetLifecycleController
{
    private readonly AppSettings _settings;
    private readonly IReadOnlyList<SensorReading> _sensors;
    private readonly IReadOnlyList<FanReading> _fans;
    private readonly ISettingsStore _store;
    private WidgetWindow? _widget;

    public WidgetLifecycleController(AppSettings settings, IReadOnlyList<SensorReading> sensors,
        IReadOnlyList<FanReading> fans, ISettingsStore store)
    {
        _settings = settings;
        _sensors = sensors;
        _fans = fans;
        _store = store;
    }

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
