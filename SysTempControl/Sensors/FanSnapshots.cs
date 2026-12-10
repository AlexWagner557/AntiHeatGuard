namespace SysTempControl;

/// <summary>Снимки оборотов вентиляторов между worker-опросом и UI-потоком.</summary>
internal sealed class FanSnapshots(int count)
{
    // Буфер принадлежит worker, снимок после публикации больше не меняется.
    internal float?[] SamplingBuffer { get; } = new float?[count];
    private float?[] _latest = new float?[count];
    private float?[]? _applied;

    internal bool Publish()
    {
        var previous = Volatile.Read(ref _latest);
        var changed = false;
        for (var index = 0; index < SamplingBuffer.Length; index++)
        {
            if (SamplingBuffer[index] is { } value && !float.IsFinite(value))
                SamplingBuffer[index] = null;
            changed |= !Nullable.Equals(SamplingBuffer[index], previous[index]);
        }

        if (changed)
            Volatile.Write(ref _latest, (float?[])SamplingBuffer.Clone());
        return changed;
    }

    internal bool ApplyTo(IReadOnlyList<FanReading> readings)
    {
        var values = Volatile.Read(ref _latest);
        if (ReferenceEquals(values, _applied)) return false;

        for (var index = 0; index < values.Length; index++)
            readings[index].Rpm = values[index];
        _applied = values;
        return true;
    }
}
