using System.Diagnostics;
using System.Threading.Channels;

namespace SysTempControl;

internal interface IDiagnosticLog
{
    void SetEnabled(bool enabled);
    void Write(string line);
    Task StopAsync();
}

internal sealed class DiagnosticLog(string path) : IDiagnosticLog
{
    private readonly object _gate = new();
    private readonly Channel<string?> _lines = Channel.CreateBounded<string?>(new BoundedChannelOptions(64)
    {
        FullMode = BoundedChannelFullMode.DropOldest,
        SingleReader = true
    });
    private Task? _writer;
    private volatile bool _enabled;

    internal bool Enabled => _enabled;

    public void SetEnabled(bool enabled)
    {
        lock (_gate)
        {
            if (_enabled == enabled) return;
            _enabled = enabled;
            if (enabled)
                _writer ??= Task.Run(() => WriteLinesAsync(path));
            else
                _lines.Writer.TryWrite(null);
        }
    }

    public void Write(string line)
    {
        if (!_enabled) return;
        lock (_gate)
        {
            if (_enabled)
                _lines.Writer.TryWrite($"{DateTime.Now:HH:mm:ss} {line}{Environment.NewLine}");
        }
    }

    public Task StopAsync()
    {
        lock (_gate)
        {
            _enabled = false;
            _lines.Writer.TryComplete();
            return _writer ?? Task.CompletedTask;
        }
    }

    private async Task WriteLinesAsync(string path)
    {
        await foreach (var line in _lines.Reader.ReadAllAsync().ConfigureAwait(false))
        {
            try
            {
                if (line is null)
                    File.Delete(path);
                else
                    await File.AppendAllTextAsync(path, line).ConfigureAwait(false);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                Trace.TraceWarning("Диагностический лог недоступен: {0}", error.Message);
            }
        }
    }
}
