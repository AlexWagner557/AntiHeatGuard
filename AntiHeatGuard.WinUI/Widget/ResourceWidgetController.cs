using Microsoft.UI.Dispatching;
using SysTempControl;

namespace AntiHeatGuard.WinUI;

/// <summary>Трею достаточно списка устройств. Текущие значения нужны виджету и открытой странице ресурсов.</summary>
internal sealed class ResourceWidgetController(AppSettings settings, ISettingsStore store,
    UiStallMonitor diagnostics, DispatcherQueue dispatcher, Action<string> log)
{
    private ResourceMonitor? _monitor;
    private WidgetLifecycleController? _window;
    private Task _discovery = Task.CompletedTask;
    private Task _stopping = Task.CompletedTask;
    private bool _settingsVisible;
    private bool _enabled;
    private bool _closed;

    internal event Action? CloseRequested;
    internal event Action? RowsChanged;
    internal ResourceReading[] Rows { get; private set; } = [];
    internal bool DiscoveryFailed { get; private set; }

    private bool NeedsSamples => settings.ResourcesEnabled && (_settingsVisible || Rows.Any(row => row.Enabled));

    internal void SetSettingsVisible(bool visible)
    {
        if (_closed || _settingsVisible == visible) return;
        _settingsVisible = visible;
        Configure();
    }

    internal void Configure(bool restorePosition = false)
    {
        if (_closed) return;
        settings.ApplyToResources(Rows);
        var justEnabled = !_enabled && settings.ResourcesEnabled;
        _enabled = settings.ResourcesEnabled;

        if (_monitor is not null)
        {
            if (NeedsSamples) UpdateWindow(restorePosition);
            else StopMonitoring();
            return;
        }

        // Повторное включение также обновляет список недавно подключённых устройств.
        if (_discovery.IsCompleted && (Rows.Length == 0 || justEnabled || NeedsSamples))
            _discovery = DiscoverAsync();
    }

    private async Task DiscoverAsync()
    {
        DiscoveryFailed = false;
        ResourceSource source;
        try
        {
            // Следующий сеанс не открывает PDH и CIM, пока предыдущий освобождает счётчики.
            await _stopping;
            if (_closed) return;
            source = await Task.Run(() => new ResourceSource(log));
        }
        catch (Exception error)
        {
            if (_closed) return;
            DiscoveryFailed = true;
            log($"Ресурсы: {error.Message}");
            RowsChanged?.Invoke();
            return;
        }

        if (_closed)
        {
            await Task.Run(source.Dispose);
            return;
        }

        // За время обнаружения пользователь мог скрыть окно или изменить выбор в трее.
        Rows = source.Rows;
        settings.ApplyToResources(Rows);
        if (NeedsSamples)
        {
            _monitor = new ResourceMonitor(source, log);
            _monitor.Changed += OnChanged;
            _monitor.Start();
            UpdateWindow();
        }
        else _stopping = Task.Run(source.Dispose);
        RowsChanged?.Invoke();
    }

    private void UpdateWindow(bool restorePosition = false)
    {
        if (_window is not null)
        {
            _window.ApplySettings(restorePosition);
            return;
        }
        if (!Rows.Any(row => row.Enabled)) return;
        _window = new WidgetLifecycleController(settings, Rows, store, diagnostics, resources: true);
        _window.CloseRequested += () => CloseRequested?.Invoke();
        _window.SetMode("Widget");
    }

    private void OnChanged(ResourceMonitor sender) => dispatcher.TryEnqueue(DispatcherQueuePriority.Low, () =>
    {
        if (_monitor == sender) sender.ApplyLatest();
    });

    private void StopMonitoring()
    {
        var monitor = _monitor;
        if (monitor is null) return;
        _monitor = null;
        monitor.Changed -= OnChanged;
        _stopping = monitor.StopAsync();
        _window?.CloseForExit();
        _window = null;
        foreach (var row in Rows) row.Apply(default);
    }

    internal void Stop()
    {
        _closed = true;
        StopMonitoring();
    }

    internal Task Stopped => Task.WhenAll(_discovery, _stopping);
}
