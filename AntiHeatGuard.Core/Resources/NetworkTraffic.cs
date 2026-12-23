using System.Net.NetworkInformation;

namespace SysTempControl;

internal sealed class NetworkTraffic(NetworkInterface adapter)
{
    private (long Received, long Sent, long Time)? _previous;

    internal ResourceSample Read()
    {
        var stats = adapter.GetIPStatistics();
        var now = Environment.TickCount64;
        var last = _previous;
        _previous = (stats.BytesReceived, stats.BytesSent, now);
        if (last is not { } previous) return default;

        var seconds = (now - previous.Time) / 1000d;
        return new(Rate(previous.Received, stats.BytesReceived, seconds),
            Rate(previous.Sent, stats.BytesSent, seconds));
    }

    internal static double? Rate(long before, long after, double seconds) =>
        seconds > 0 && after >= before ? (after - before) * 0.008 / seconds : null;
}
