using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace SysTempControl;

/// <summary>Запрос бодрствования принадлежит дескриптору и не привязан к потоку таймера.</summary>
internal sealed class WindowsPower : IDisposable
{
    private SafeFileHandle? _request;

    internal string? SetAwake(bool enabled)
    {
        if (!enabled) return Release();
        if (_request is not null) return null;

        var context = new ReasonContext { Flags = 1, Reason = "Anti Heat Guard" };
        var handle = PowerCreateRequest(ref context);
        if (!handle.IsInvalid && PowerSetRequest(handle, RequestType.System))
        {
            if (PowerSetRequest(handle, RequestType.Display))
            {
                _request = handle;
                return null;
            }
            var displayError = new Win32Exception();
            PowerClearRequest(handle, RequestType.System);
            handle.Dispose();
            return displayError.Message;
        }
        var error = new Win32Exception();
        handle.Dispose();
        return error.Message;
    }

    private string? Release()
    {
        using var handle = _request;
        if (handle is null) return null;
        _request = null;
        var displayError = PowerClearRequest(handle, RequestType.Display) ? null : new Win32Exception();
        return PowerClearRequest(handle, RequestType.System)
            ? displayError?.Message : new Win32Exception().Message;
    }

    public void Dispose() => Release();

    internal static async Task<string?> RequestShutdownAsync()
    {
        using var process = Process.Start(new ProcessStartInfo(
            ScheduleService.ShutdownExecutable, ScheduleService.ShutdownArguments)
        {
            CreateNoWindow = true,
            UseShellExecute = false
        });
        if (process is null) return "shutdown.exe";

        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        try
        {
            await process.WaitForExitAsync(timeout.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // Результат неизвестен. Автоматический повтор недопустим.
            return $"shutdown.exe: {new Win32Exception(1460).Message}";
        }
        var code = process.ExitCode;
        return code == 0 ? null : $"shutdown.exe ({code}): {new Win32Exception(code).Message}";
    }

    private enum RequestType { Display = 0, System = 1 }

    // REASON_CONTEXT с POWER_REQUEST_CONTEXT_SIMPLE_STRING, размер объединения для x64.
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode, Size = 32)]
    private struct ReasonContext
    {
        public uint Version;
        public uint Flags;
        public string Reason;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern SafeFileHandle PowerCreateRequest(ref ReasonContext context);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool PowerSetRequest(SafeFileHandle request, RequestType type);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool PowerClearRequest(SafeFileHandle request, RequestType type);
}
