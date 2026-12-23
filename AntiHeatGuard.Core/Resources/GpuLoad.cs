using System.Globalization;

namespace SysTempControl;

internal sealed class GpuLoad
{
    private readonly Dictionary<(long Adapter, int Engine), double> _engines = [];

    internal void Clear() => _engines.Clear();

    // pid_42_luid_0x00000000_0x00011FD6_phys_0_eng_2_engtype_Copy
    internal void Add(ReadOnlySpan<char> instance, double percent)
    {
        var luid = instance.IndexOf("_luid_0x");
        var engine = instance.IndexOf("_eng_");
        if (luid < 0 || engine < 0 || instance.Length < luid + 27) return;
        var id = instance[(engine + 5)..];
        var end = id.IndexOf('_');
        if (end < 0 || !int.TryParse(id[..end], out var index)) return;
        if (!Hex(instance.Slice(luid + 8, 8), out var high)
            || !Hex(instance.Slice(luid + 19, 8), out var low)) return;

        var key = (((long)high << 32) | low, index);
        _engines[key] = _engines.GetValueOrDefault(key) + percent;
    }

    private static bool Hex(ReadOnlySpan<char> text, out uint value) =>
        uint.TryParse(text, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out value);

    internal double? Peak(long adapter)
    {
        double? peak = null;
        foreach (var (key, load) in _engines)
            if (key.Adapter == adapter) peak = Math.Clamp(Math.Max(peak ?? 0, load), 0, 100);
        return peak;
    }
}
