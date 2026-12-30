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
    private readonly bool _resources;

    internal WidgetLifecycleController(AppSettings settings,
        IEnumerable<IDisplayRow> sources, ISettingsStore store, UiStallMonitor uiDiagnostics, bool resources = false)
    {
        _resources = resources;
        _settings = settings;
        _sources = sources.ToArray();
        _store = store;
        _uiDiagnostics = uiDiagnostics;
    }

    internal bool IsMoving => _widget?.IsMoving == true;
    internal event Action? MoveFinished;
    internal event Action? CloseRequested;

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
        if (_widget?.ShowRequested == true) _widget.ReplaceSources(_sources);
    }

    internal void ApplySettings(bool restorePosition = false)
    {
        if (_widget is null) return;
        // Не корректируем координаты импортированного скрытого окна под текущий экран.
        if (restorePosition && !_resources && _settings.Mode == "Tray") _widget.HideWidget();
        _widget.ApplySettings(_settings, restorePosition);
    }

    internal void CloseForExit() => _widget?.CloseForExit();

    private void Show()
    {
        if (_widget is null)
        {
            _widget = new WidgetWindow(_sources, _uiDiagnostics, _resources);
            _widget.PositionChanged += SavePosition;
            _widget.MoveFinished += () => MoveFinished?.Invoke();
            _widget.CloseRequested += () => CloseRequested?.Invoke();
            _widget.Closed += (_, _) => _widget = null;
            _widget.ApplySettings(_settings);
        }
        else if (!_widget.ShowRequested) _widget.ReplaceSources(_sources);
        _widget.ShowWidget();
    }

    private void SavePosition() => _store.QueueSave(_settings);
}
