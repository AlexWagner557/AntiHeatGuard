using System.Runtime.InteropServices;

namespace SysTempControl;

// Все показатели снимаются одним запросом PDH. Английские пути работают и на русской Windows.
internal sealed class ResourceCounters : IDisposable
{
    private const uint DoubleFormat = 0x200;
    private const uint MoreData = 0x800007D2;
    private readonly nint _query;
    private readonly nint _cpu, _clock, _disks, _gpu;
    // PDH записывает в массив указатели на имена внутри него же. Адрес должен быть стабилен до конца разбора.
    private byte[] _buffer = [];
    internal GpuLoad Graphics { get; } = new();
    internal Dictionary<string, double> Disks { get; } = [];

    internal ResourceCounters()
    {
        if (PdhOpenQueryW(null, 0, out _query) != 0) return;
        _cpu = Add(@"\Processor(_Total)\% Processor Time");
        _clock = Add(@"\Processor Information(_Total)\Processor Frequency");
        _disks = Add(@"\PhysicalDisk(*)\% Idle Time");
        _gpu = Add(@"\GPU Engine(*)\Utilization Percentage");
        PdhCollectQueryData(_query);
    }

    private nint Add(string path) =>
        PdhAddEnglishCounterW(_query, path, 0, out var handle) == 0 ? handle : 0;

    internal Func<ResourceSample> TrackGpu(GpuAdapter adapter)
    {
        var memory = _query == 0 ? 0 : Add(adapter.CounterPath);
        return () => adapter.Sample(Graphics.Peak(adapter.Id), Read(memory));
    }

    internal ResourceSample Collect()
    {
        Disks.Clear();
        Graphics.Clear();
        if (_query == 0 || PdhCollectQueryData(_query) != 0) return default;
        ReadInstances(_disks);
        ReadInstances(_gpu);
        return new(Read(_cpu), Read(_clock) / 1000);
    }

    private static double? Read(nint counter) =>
        counter != 0 && PdhGetFormattedCounterValue(counter, DoubleFormat, 0, out var value) == 0
        && value.Status <= 1 ? value.Number : null;

    private void ReadInstances(nint counter)
    {
        if (counter == 0) return;
        var size = (uint)_buffer.Length;
        var address = size == 0 ? 0 : Marshal.UnsafeAddrOfPinnedArrayElement(_buffer, 0);
        var result = PdhGetFormattedCounterArrayW(counter, DoubleFormat, ref size, out var count, address);
        if (result == MoreData)
        {
            size = checked(size + 4096);
            _buffer = GC.AllocateArray<byte>(checked((int)size), pinned: true);
            address = Marshal.UnsafeAddrOfPinnedArrayElement(_buffer, 0);
            result = PdhGetFormattedCounterArrayW(counter, DoubleFormat, ref size, out count, address);
        }
        if (result != 0) return;

        var items = MemoryMarshal.Cast<byte, CounterItem>(_buffer.AsSpan());
        if (count > items.Length) return;
        foreach (ref readonly var item in items[..(int)count])
        {
            if (item.Value.Status > 1 || !double.IsFinite(item.Value.Number)) continue;
            var offset = item.Name - address;
            if ((nuint)offset >= (nuint)_buffer.Length) continue;
            var text = MemoryMarshal.Cast<byte, char>(_buffer.AsSpan((int)offset));
            var length = text.IndexOf('\0');
            if (length <= 0) continue;

            // В одном кадре GPU могут быть сотни счётчиков. Имя нужно только на время разбора.
            var name = text[..length];
            if (counter == _gpu) Graphics.Add(name, item.Value.Number);
            else if (char.IsAsciiDigit(name[0])) Disks[name.ToString()] = Math.Clamp(100 - item.Value.Number, 0, 100);
        }
    }

    public void Dispose()
    {
        if (_query != 0) PdhCloseQuery(_query);
        _buffer = [];
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct CounterValue { internal uint Status; internal double Number; }
    [StructLayout(LayoutKind.Sequential)]
    private struct CounterItem { internal nint Name; internal CounterValue Value; }

    [DllImport("pdh.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern uint PdhOpenQueryW(string? source, nint user, out nint query);
    [DllImport("pdh.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern uint PdhAddEnglishCounterW(nint query, string path, nint user, out nint counter);
    [DllImport("pdh.dll")]
    private static extern uint PdhCollectQueryData(nint query);
    [DllImport("pdh.dll")]
    private static extern uint PdhGetFormattedCounterValue(nint counter, uint format, nint type, out CounterValue value);
    [DllImport("pdh.dll", ExactSpelling = true)]
    private static extern uint PdhGetFormattedCounterArrayW(nint counter, uint format, ref uint size, out uint count, nint buffer);
    [DllImport("pdh.dll")]
    private static extern uint PdhCloseQuery(nint query);
}
