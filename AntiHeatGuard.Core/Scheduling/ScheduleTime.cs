using System.Globalization;

namespace SysTempControl;

internal static class ScheduleTime
{
    internal static bool TryParse(string? value, out TimeSpan time) =>
        TimeSpan.TryParseExact(value, @"hh\:mm", CultureInfo.InvariantCulture, out time);

    internal static string Normalize(string? value, string fallback) =>
        TryParse(value, out var time) ? time.ToString(@"hh\:mm", CultureInfo.InvariantCulture) : fallback;
}
