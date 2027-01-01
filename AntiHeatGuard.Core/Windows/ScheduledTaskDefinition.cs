using System.Globalization;
using System.Xml.Linq;

namespace SysTempControl;

/// <summary>XML заданий Windows: подпись AHG, рабочая папка и параметры запуска.</summary>
internal static class ScheduledTaskDefinition
{
    private static readonly XNamespace Ns = "http://schemas.microsoft.com/windows/2004/02/mit/task";

    private const string Author = "AHG — Anti Heat Guard";
    private static string Description => $"Создано AHG (Anti Heat Guard). Папка запуска AHG: {AppContext.BaseDirectory}";

    internal static bool IsOurs(XElement? registration, string name)
    {
        // При выводе в OEM-кодировке schtasks заменяет длинное тире дефисом.
        var author = registration?.Element(Ns + "Author")?.Value;
        var uri = registration?.Element(Ns + "URI")?.Value;
        return author?.Replace('—', '-') == Author.Replace('—', '-')
            && string.Equals(uri?.TrimStart('\\'), name, StringComparison.OrdinalIgnoreCase);
    }

    internal static string MoveLogon(XElement task, string executable)
    {
        // Сохраняем учётную запись, задержку, аргументы, условия и уровень запуска.
        var registration = task.Element(Ns + "RegistrationInfo")!;
        registration.SetElementValue(Ns + "Author", Author);
        registration.SetElementValue(Ns + "Description", Description);
        var action = task.Element(Ns + "Actions")!.Element(Ns + "Exec")!;
        action.SetElementValue(Ns + "Command", executable);
        action.SetElementValue(Ns + "WorkingDirectory", Path.GetDirectoryName(executable));
        return new XDeclaration("1.0", "UTF-16", null) + Environment.NewLine + task;
    }

    internal static string Logon(string taskName, string executablePath) =>
        Build(taskName, executablePath, "", "HighestAvailable",
            new XElement(Ns + "LogonTrigger",
                new XElement(Ns + "Enabled", true),
                new XElement(Ns + "Delay", "PT15S")));

    internal static string Daily(string taskName, string executablePath, string arguments,
        string time, bool elevated)
    {
        if (!ScheduleTime.TryParse(time, out var clock))
            throw new ArgumentException("Ожидается локальное время ЧЧ:ММ.", nameof(time));
        return Calendar(taskName, executablePath, arguments, DateTime.Today + clock, elevated,
            startWhenAvailable: true);
    }

    internal static string DailyShutdown(TimeSpan clock, DateTime localNow)
    {
        // 04:00 — начало предупреждения. Пропущенное выключение нельзя переносить на вход в Windows.
        var next = localNow.Date + clock;
        if (next <= localNow) next = next.AddDays(1);
        return Calendar(ScheduleIdentity.ShutdownTask, ScheduleService.ShutdownExecutable,
            ScheduleService.ShutdownArguments, next, elevated: true, startWhenAvailable: false);
    }

    private static string Calendar(string taskName, string executablePath, string arguments,
        DateTime localStart, bool elevated, bool startWhenAvailable)
    {
        var start = localStart.ToString("yyyy-MM-dd'T'HH:mm:ss", CultureInfo.InvariantCulture);
        return Build(taskName, executablePath, arguments,
            elevated ? "HighestAvailable" : "LeastAvailable",
            new XElement(Ns + "CalendarTrigger",
                new XElement(Ns + "StartBoundary", start),
                new XElement(Ns + "Enabled", true),
                new XElement(Ns + "ScheduleByDay",
                    new XElement(Ns + "DaysInterval", 1))), startWhenAvailable);
    }

    private static string Build(string taskName, string executablePath, string arguments,
        string runLevel, XElement trigger, bool startWhenAvailable = true)
    {
        var executable = Path.GetFullPath(executablePath);
        var workingDirectory = Path.GetDirectoryName(executable) ?? AppContext.BaseDirectory;
        var document = new XDocument(
            new XDeclaration("1.0", "UTF-16", null),
            new XElement(Ns + "Task",
                new XAttribute("version", "1.2"),
                new XElement(Ns + "RegistrationInfo",
                    new XElement(Ns + "Author", Author),
                    new XElement(Ns + "Description", Description),
                    new XElement(Ns + "URI", @"\" + taskName.TrimStart('\\'))),
                new XElement(Ns + "Triggers", trigger),
                new XElement(Ns + "Principals",
                    new XElement(Ns + "Principal",
                        new XAttribute("id", "Author"),
                        new XElement(Ns + "LogonType", "InteractiveToken"),
                        new XElement(Ns + "RunLevel", runLevel))),
                new XElement(Ns + "Settings",
                    new XElement(Ns + "MultipleInstancesPolicy", "IgnoreNew"),
                    new XElement(Ns + "DisallowStartIfOnBatteries", false),
                    new XElement(Ns + "StopIfGoingOnBatteries", false),
                    new XElement(Ns + "AllowHardTerminate", true),
                    new XElement(Ns + "StartWhenAvailable", startWhenAvailable),
                    new XElement(Ns + "WakeToRun", false),
                    new XElement(Ns + "Enabled", true),
                    new XElement(Ns + "ExecutionTimeLimit", "PT0S")),
                new XElement(Ns + "Actions",
                    new XAttribute("Context", "Author"),
                    new XElement(Ns + "Exec",
                        new XElement(Ns + "Command", executable),
                        new XElement(Ns + "Arguments", arguments),
                        new XElement(Ns + "WorkingDirectory", workingDirectory)))));
        return document.Declaration + Environment.NewLine + document.Root;
    }
}
