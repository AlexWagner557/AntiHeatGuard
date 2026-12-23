using Microsoft.UI.Dispatching;
using SysTempControl;

namespace AntiHeatGuard.WinUI;

/// <summary>Общий список для трея и настроек. Опрос работает только при включённом окне.</summary>
internal sealed class ResourceWidgetController(AppSettings settings, ISettingsStore store,
    UiStallMonitor diagnostics, DispatcherQueue dispatcher, Action<string> log)
{
    private ResourceMonitor? _monitor;
    private WidgetLifecycleController? _window;
    private Task _stopping = Task.CompletedTask;

    internal event Action? CloseRequested;
    internal event Action? RowsChanged;
    internal ResourceReading[] Rows { get; private set; } = [];

    private bool _discovering;
    internal bool DiscoveryFailed { get; private set; }

    internal void Configure()
    {
        settings.ApplyToResources(Rows);
        if (!settings.ResourcesEnabled)
        {
            Stop();
            if (Rows.Length == 0 && !_discovering) _ = DiscoverAsync();
            return;
        }
        if (_monitor is not null)
        {
            _window?.ApplySettings();
            return;
        }
        DiscoveryFailed = false;
        _monitor = new ResourceMonitor(log);
        _monitor.Changed += OnChanged;
        _monitor.Start();
    }

    private async Task DiscoverAsync()
    {
        _discovering = true;
        DiscoveryFailed = false;
        try
        {
            var rows = await Task.Run(() =>
            {
                using var source = new ResourceSource(log);
                return source.Rows;
            });
            if (_monitor is not null || Rows.Length > 0) return;
            Rows = rows;
            settings.ApplyToResources(rows);
        }
        catch (Exception error)
        {
            if (_monitor is not null || Rows.Length > 0) return;
            DiscoveryFailed = true;
            log($"Ресурсы: {error.Message}");
        }
        finally { _discovering = false; }
        RowsChanged?.Invoke();
    }

    private void OnChanged() => dispatcher.TryEnqueue(DispatcherQueuePriority.Low, Apply);

    private void Apply()
    {
        if (_monitor is null) return;
        _monitor.ApplyLatest();
        if (_window is not null || _monitor.Rows.Length == 0) return;
        Rows = _monitor.Rows;
        settings.ApplyToResources(Rows);
        _window = new WidgetLifecycleController(settings, Rows, store, diagnostics, resources: true);
        _window.CloseRequested += () => CloseRequested?.Invoke();
        _window.SetMode("Widget");
        RowsChanged?.Invoke();
    }

    internal void Stop()
    {
        if (_monitor is null) return;
        _window?.CloseForExit();
        foreach (var row in Rows) row.Apply(default);
        _window = null;
        _monitor.Changed -= OnChanged;
        var stopping = _monitor.StopAsync();
        _stopping = _stopping.IsCompleted ? stopping : Task.WhenAll(_stopping, stopping);
        _monitor = null;
    }

    internal Task Stopped => _stopping;
}
