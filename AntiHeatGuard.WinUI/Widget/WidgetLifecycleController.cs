using SysTempControl;

namespace AntiHeatGuard.WinUI;

/// <summary>Создание, скрытие и закрытие виджета отделены от composition root приложения.</summary>
internal sealed class WidgetLifecycleController
{
    private readonly Func<AppSettings> _settings;
    private readonly IReadOnlyList<SensorReading> _sensors;
    private readonly IReadOnlyList<FanReading> _fans;
    private readonly Action _savePosition;
    private WidgetWindow? _widget;

    internal WidgetLifecycleController(Func<AppSettings> settings, IReadOnlyList<SensorReading> sensors,
        IReadOnlyList<FanReading> fans, Action savePosition)
    {
        _settings = settings;
        _sensors = sensors;
        _fans = fans;
        _savePosition = savePosition;
    }

    internal void SetMode(string mode)
    {
        if (mode == "Tray") _widget?.HideWidget();
        else Show();
    }

    internal void ApplySettings() => _widget?.ApplySettings(_settings());

    internal void CloseForExit() => _widget?.CloseForExit();

    private void Show()
    {
        if (_widget is null)
        {
            _widget = new WidgetWindow(_sensors, _fans);
            _widget.PositionChanged += _savePosition;
            _widget.CloseRequested += () => _widget?.HideWidget();
            _widget.Closed += (_, _) => _widget = null;
            _widget.ApplySettings(_settings());
        }
        _widget.ShowWidget();
    }
}
