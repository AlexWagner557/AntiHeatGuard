namespace SysTempControl;

internal readonly record struct GpuAdapter(long Id, string Name, int AdapterType, long DedicatedBytes, long SharedBytes)
{
    // D3DKMT_ADAPTERTYPE.HybridIntegrated. У встроенной карты может быть небольшой резерв VRAM.
    private const int HybridIntegrated = 1 << 5;
    internal bool UsesShared => (AdapterType & HybridIntegrated) != 0 || DedicatedBytes <= 0;

    internal string CounterPath
    {
        get
        {
            var instance = $"luid_0x{(uint)(Id >> 32):X8}_0x{(uint)Id:X8}_phys_0";
            var counter = UsesShared ? "Shared Usage" : "Dedicated Usage";
            return $@"\GPU Adapter Memory({instance})\{counter}";
        }
    }

    internal ResourceSample Sample(double? load, double? usedBytes)
    {
        var capacity = UsesShared ? SharedBytes : DedicatedBytes;
        return capacity > 0 && usedBytes is >= 0 && double.IsFinite(usedBytes.Value)
            ? ResourceSample.WithMemory(load, usedBytes.Value, capacity)
            : new ResourceSample(load);
    }
}
