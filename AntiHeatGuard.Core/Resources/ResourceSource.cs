using System.Net.NetworkInformation;
using System.Runtime.InteropServices;

namespace SysTempControl;

internal sealed class ResourceSource : IDisposable
{
    private readonly ResourceCounters _counters = new();
    private readonly List<(ResourceReading Row, Func<ResourceSample> Read)> _meters = [];
    private readonly Action<string>? _log;
    private ResourceSample _cpu;
    internal ResourceReading[] Rows { get; }

    internal ResourceSource(Action<string>? log)
    {
        _log = log;
        _meters.Add((new(ResourceKind.Cpu, "CPU", "CPU"), () => _cpu));
        _meters.Add((new(ResourceKind.Memory, "RAM", "RAM"), Memory));
        _counters.Collect();
        Discover(AddDisks);
        Discover(AddNetwork);
        Discover(AddGraphics);
        Rows = _meters.Select(m => m.Row).ToArray();
    }

    private void Discover(Action discover)
    {
        try { discover(); }
        catch (Exception error) { _log?.Invoke($"Ресурсы, {discover.Method.Name}: {error.Message}"); }
    }

    private void AddDisks()
    {
        foreach (var (id, kind, name, uniqueId) in ResourceDevices.Disks())
        {
            var instance = _counters.Disks.Keys.FirstOrDefault(key => key.Split(' ')[0] == id);
            var label = $"{kind}{id}";
            var prefix = id + " ";
            _meters.Add((new(ResourceKind.Disk, label, $"{kind} {instance ?? id}", name, $"disk:{uniqueId}"), () =>
            {
                foreach (var (key, value) in _counters.Disks)
                    if (key == id || key.StartsWith(prefix, StringComparison.Ordinal)) return new(value);
                return default;
            }));
        }
    }

    private void AddNetwork()
    {
        int ethernet = 0, wifi = 0;
        foreach (var adapter in ResourceDevices.PhysicalAdapters())
        {
            var label = adapter.NetworkInterfaceType == NetworkInterfaceType.Wireless80211
                ? $"WiFi{++wifi:00}" : $"Eth{++ethernet:00}";
            var traffic = new NetworkTraffic(adapter);
            _meters.Add((new(ResourceKind.Network, label, adapter.Name, adapter.Description, $"net:{adapter.Id}"), traffic.Read));
        }
    }

    private void AddGraphics()
    {
        int index = 0;
        // LUID меняется при перезагрузке. Номер различает несколько карт одной модели.
        var models = new Dictionary<string, int>();
        foreach (var gpu in ResourceDevices.Graphics())
        {
            var label = gpu.Name.Contains("UHD") ? "UHD" : ++index == 1 ? "GPU" : $"GPU{index}";
            var title = gpu.UsesShared ? $"{label} · RAM" : $"{label} · VRAM";
            int number = models[gpu.Name] = models.GetValueOrDefault(gpu.Name) + 1;
            var id = $"gpu:{gpu.Name}:{number}";
            _meters.Add((new(ResourceKind.Gpu, label, title, gpu.Name, id), _counters.TrackGpu(gpu)));
        }
    }

    internal ResourceSample[] Read()
    {
        _cpu = _counters.Collect();
        var samples = new ResourceSample[_meters.Count];
        for (int i = 0; i < samples.Length; i++)
        {
            try { samples[i] = _meters[i].Read(); }
            catch (NetworkInformationException) { samples[i] = default; }
        }
        return samples;
    }

    private static ResourceSample Memory()
    {
        var memory = new MemoryStatus { Length = (uint)Marshal.SizeOf<MemoryStatus>() };
        if (!GlobalMemoryStatusEx(ref memory) || memory.Total == 0) return default;
        var used = memory.Total - memory.Available;
        return ResourceSample.WithMemory(100d * used / memory.Total, used, memory.Total);
    }

    [StructLayout(LayoutKind.Sequential, Size = 64)]
    private struct MemoryStatus { internal uint Length, Load; internal ulong Total, Available; }
    [DllImport("kernel32.dll")]
    private static extern bool GlobalMemoryStatusEx(ref MemoryStatus status);

    public void Dispose() => _counters.Dispose();
}
