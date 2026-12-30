namespace SysTempControl;

/// <summary>Один сеанс опроса владеет открытыми счётчиками и последним неприменённым кадром.</summary>
internal sealed class ResourceMonitor
{
    private readonly SensorPollLoop _loop;
    private readonly ResourceSource _source;
    private ResourceSample[]? _pending;

    internal ResourceMonitor(ResourceSource source, Action<string>? log)
    {
        _source = source;
        _loop = new SensorPollLoop(Sample, source.Dispose, log);
    }

    internal event Action<ResourceMonitor>? Changed;

    internal void Start()
    {
        _loop.Start(1000);
        _loop.RequestUpdate();
    }

    private void Sample()
    {
        if (Interlocked.Exchange(ref _pending, _source.Read()) is null) Changed?.Invoke(this);
    }

    internal void ApplyLatest()
    {
        var frame = Interlocked.Exchange(ref _pending, null);
        if (frame is null) return;
        var rows = _source.Rows;
        for (int i = 0; i < frame.Length; i++)
            rows[i].Apply(frame[i]);
    }

    internal Task StopAsync() => _loop.StopAsync();
}
