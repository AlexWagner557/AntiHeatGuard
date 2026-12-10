namespace SysTempControl;

/// <summary>Снимки оборотов и заданных процентов между worker-опросом и UI-потоком.</summary>
internal sealed class FanSnapshots(int count)
{
    // Буферы принадлежат worker, снимки после публикации больше не меняются.
    internal float?[] SamplingBuffer { get; } = new float?[count];
    internal float?[] SamplingPercentBuffer { get; } = new float?[count];
    private Snapshot _latest = new(new float?[count], new float?[count]);
    private Snapshot? _applied;

    internal bool Publish()
    {
        var previous = Volatile.Read(ref _latest);
        var changed = false;
        for (var index = 0; index < SamplingBuffer.Length; index++)
        {
            if (SamplingBuffer[index] is { } value && !float.IsFinite(value))
                SamplingBuffer[index] = null;
            changed |= !Nullable.Equals(SamplingBuffer[index], previous.Rpms[index]);
            changed |= !Nullable.Equals(SamplingPercentBuffer[index], previous.Percents[index]);
        }

        if (changed)
        {
            var next = new Snapshot((float?[])SamplingBuffer.Clone(), (float?[])SamplingPercentBuffer.Clone());
            Volatile.Write(ref _latest, next);
        }
        return changed;
    }

    internal bool ApplyTo(IReadOnlyList<FanReading> readings)
    {
        var values = Volatile.Read(ref _latest);
        if (ReferenceEquals(values, _applied)) return false;

        for (var index = 0; index < values.Rpms.Length; index++)
        {
            readings[index].Rpm = values.Rpms[index];
            readings[index].Percent = values.Percents[index];
        }
        _applied = values;
        return true;
    }

    private sealed record Snapshot(float?[] Rpms, float?[] Percents);
}
