namespace SysTempControl;

internal sealed class TemperatureSnapshots(int count)
{
    // Буфер принадлежит worker, снимок после публикации больше не меняется.
    internal float?[] SamplingBuffer { get; } = new float?[count];
    private float?[] _latest = new float?[count];
    private float?[]? _applied;

    internal float? Latest(int index) => Volatile.Read(ref _latest)[index];

    internal bool Publish()
    {
        var previous = Volatile.Read(ref _latest);
        var changed = false;
        for (var index = 0; index < SamplingBuffer.Length; index++)
        {
            if (SamplingBuffer[index] is { } value && !float.IsFinite(value))
                SamplingBuffer[index] = null;
            changed |= SamplingBuffer[index] != previous[index];
        }

        if (changed)
            Volatile.Write(ref _latest, (float?[])SamplingBuffer.Clone());
        return changed;
    }

    internal bool ApplyTo(IReadOnlyList<SensorReading> readings)
    {
        var values = Volatile.Read(ref _latest);
        if (ReferenceEquals(values, _applied)) return false;

        for (var index = 0; index < values.Length; index++)
            readings[index].Temperature = values[index];
        _applied = values;
        return true;
    }
}
