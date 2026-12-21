using SysTempControl;

namespace AntiHeatGuard.WinUI;

/// <summary>Создание, скрытие и замена источников виджета отделены от composition root.</summary>
internal sealed class WidgetLifecycleController
{
    private readonly AppSettings _settings;
    private readonly ISettingsStore _store;
    private readonly UiStallMonitor _uiDiagnostics;
    private IDisplayRow[] _sources;
    private WidgetWindow? _widget;

    internal WidgetLifecycleController(AppSettings settings,
        IEnumerable<IDisplayRow> sources, ISettingsStore store, UiStallMonitor uiDiagnostics)
    {
        _settings = settings;
        _sources = sources.ToArray();
        _store = store;
        _uiDiagnostics = uiDiagnostics;
    }

    internal bool IsMoving => _widget?.IsMoving == true;
    internal event Action? MoveFinished;

    internal void SetMode(string mode)
    {
        if (mode == "Tray") _widget?.HideWidget();
        else Show();
    }

    internal void ReplaceSources(IReadOnlyList<SensorReading> sensors,
        IReadOnlyList<FanReading> fans)
    {
        using var scope = _uiDiagnostics.Measure("Widget.ReplaceSources");
        _sources = sensors.Cast<IDisplayRow>().Concat(fans).ToArray();
        _widget?.ReplaceSources(_sources);
    }

    internal void ApplySettings() => _widget?.ApplySettings(_settings);

    internal void CloseForExit() => _widget?.CloseForExit();

    private void Show()
    {
        if (_widget is null)
        {
            _widget = new WidgetWindow(_sources, _uiDiagnostics);
            _widget.PositionChanged += SavePosition;
            _widget.MoveFinished += () => MoveFinished?.Invoke();
            _widget.CloseRequested += () => _widget?.HideWidget();
            _widget.Closed += (_, _) => _widget = null;
            _widget.ApplySettings(_settings);
        }
        _widget.ShowWidget();
    }

    private void SavePosition() => _store.QueueSave(_settings);
}
