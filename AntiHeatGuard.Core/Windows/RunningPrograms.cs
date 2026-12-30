using System.Diagnostics;
using System.Runtime.InteropServices;

namespace SysTempControl;

/// <summary>Снимок имён для правил охлаждения. Подробные сведения о потоках программ не нужны.</summary>
internal static class RunningPrograms
{
    internal static HashSet<string> Names()
    {
        if (!WTSEnumerateProcessesW(0, 0, 1, out var buffer, out var count))
            return ReadViaProcessApi();

        try
        {
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var stride = Marshal.SizeOf<ProcessInfo>();
            for (var index = 0; index < count; index++)
            {
                var info = Marshal.PtrToStructure<ProcessInfo>(buffer + index * stride);
                var name = Marshal.PtrToStringUni(info.Name);
                if (string.IsNullOrEmpty(name)) continue;
                names.Add(name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? name[..^4] : name);
            }
            return names;
        }
        finally { WTSFreeMemory(buffer); }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ProcessInfo
    {
        public uint SessionId, ProcessId;
        public nint Name, UserSid;
    }

    [DllImport("wtsapi32.dll", ExactSpelling = true)]
    private static extern bool WTSEnumerateProcessesW(nint server, int reserved, int version,
        out nint buffer, out int count);

    [DllImport("wtsapi32.dll", ExactSpelling = true)]
    private static extern void WTSFreeMemory(nint buffer);

    // Сохраняем работу групп на машинах, где перечисление через WTS недоступно.
    private static HashSet<string> ReadViaProcessApi()
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var process in Process.GetProcesses())
        {
            try { names.Add(process.ProcessName); }
            catch (InvalidOperationException) { }
            finally { process.Dispose(); }
        }
        return names;
    }
}
