using System.Diagnostics;

namespace SysTempControl;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        // Диагностика не трогает трей и настройки — работает и при запущенной копии.
        if (DiagnosticCommands.TryProbeFans(args)) return;
        if (DiagnosticCommands.TrySaveIcons(args)) return;

        ApplicationConfiguration.Initialize();
        if (DiagnosticCommands.TrySaveAboutScreenshot(args)) return;
        if (DiagnosticCommands.TrySaveSettingsScreenshot(args)) return;
        if (DiagnosticCommands.TrySaveMenuScreenshot(args)) return;

        using var instance = SingleInstance.TryAcquire();
        if (instance is null) return;

        try
        {
            var selfTest = Option(args, "--selftest=");
            using var context = new TrayAppContext(Option(args, "--mode="), TryGetExitInterval(selfTest, out _));
            using var exitTimer = CreateExitTimer(selfTest, context.ExitThread);
            Application.Run(context);
        }
        catch (Exception error)
        {
            WriteCrashLog(error);
        }
    }

    private static System.Windows.Forms.Timer? CreateExitTimer(string? value, Action exit)
    {
        if (!TryGetExitInterval(value, out var interval)) return null;

        var timer = new System.Windows.Forms.Timer { Interval = interval };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            exit();
        };
        timer.Start();
        return timer;
    }

    internal static bool TryGetExitInterval(string? value, out int interval)
    {
        interval = 0;
        if (!int.TryParse(value, out var seconds) || seconds <= 0 || seconds > int.MaxValue / 1000)
            return false;
        interval = seconds * 1000;
        return true;
    }

    private static string? Option(string[] args, string prefix) =>
        args.FirstOrDefault(arg => arg.StartsWith(prefix, StringComparison.Ordinal))?[prefix.Length..];

    private static void WriteCrashLog(Exception error)
    {
        try { File.WriteAllText(Path.Combine(AppContext.BaseDirectory, "AntiHeatGuard-crash.log"), error.ToString()); }
        catch (Exception ioError) when (ioError is IOException or UnauthorizedAccessException)
        {
            Trace.TraceError("{0}{1}{2}", ioError.Message, Environment.NewLine, error);
        }
    }
}
