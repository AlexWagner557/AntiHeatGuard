using System.Xml.Linq;

namespace SysTempControl;

/// <summary>XML заданий Windows: подпись AHG, рабочая папка и параметры запуска.</summary>
internal static class ScheduledTaskDefinition
{
    private static readonly XNamespace Ns = "http://schemas.microsoft.com/windows/2004/02/mit/task";

    internal static string Logon(string taskName, string executablePath) =>
        Build(taskName, executablePath, "", "HighestAvailable",
            new XElement(Ns + "LogonTrigger",
                new XElement(Ns + "Enabled", true),
                new XElement(Ns + "Delay", "PT15S")));

    internal static string Daily(string taskName, string executablePath, string arguments,
        string time, bool elevated)
    {
        var start = $"{DateTime.Today:yyyy-MM-dd}T{ScheduleTime.Normalize(time, "08:00")}:00";
        return Build(taskName, executablePath, arguments,
            elevated ? "HighestAvailable" : "LeastAvailable",
            new XElement(Ns + "CalendarTrigger",
                new XElement(Ns + "StartBoundary", start),
                new XElement(Ns + "Enabled", true),
                new XElement(Ns + "ScheduleByDay",
                    new XElement(Ns + "DaysInterval", 1))));
    }

    private static string Build(string taskName, string executablePath, string arguments,
        string runLevel, XElement trigger)
    {
        var executable = Path.GetFullPath(executablePath);
        var workingDirectory = Path.GetDirectoryName(executable) ?? AppContext.BaseDirectory;
        var document = new XDocument(
            new XDeclaration("1.0", "UTF-8", null),
            new XElement(Ns + "Task",
                new XAttribute("version", "1.2"),
                new XElement(Ns + "RegistrationInfo",
                    new XElement(Ns + "Author", "AHG — Anti Heat Guard"),
                    new XElement(Ns + "Description",
                        $"Создано AHG (Anti Heat Guard). Папка запуска AHG: {AppContext.BaseDirectory}"),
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
                    new XElement(Ns + "StartWhenAvailable", true),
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
