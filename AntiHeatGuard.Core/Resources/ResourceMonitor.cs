namespace SysTempControl;

/// <summary>Опрос принадлежит окну ресурсов. При его закрытии освобождаем счётчики.</summary>
internal sealed class ResourceMonitor
{
    private readonly SensorPollLoop _loop;
    private readonly Action<string>? _log;
    private ResourceSource? _source;
    private ResourceSample[]? _pending;

    internal ResourceMonitor(Action<string>? log)
    {
        _log = log;
        _loop = new SensorPollLoop(Sample, () => _source?.Dispose(), log);
    }

    internal event Action? Changed;
    internal ResourceReading[] Rows => _source?.Rows ?? [];

    internal void Start()
    {
        _loop.Start(1000);
        _loop.RequestUpdate();
    }

    private void Sample()
    {
        _source ??= new ResourceSource(_log);
        if (Interlocked.Exchange(ref _pending, _source.Read()) is null) Changed?.Invoke();
    }

    internal void ApplyLatest()
    {
        var frame = Interlocked.Exchange(ref _pending, null);
        if (frame is null) return;
        var rows = Rows;
        for (int i = 0; i < frame.Length; i++)
            rows[i].Apply(frame[i]);
    }

    internal Task StopAsync() => _loop.StopAsync();
}
