using System.Xml.Linq;

namespace SysTempControl;

/// <summary>Автозапуск принадлежит Планировщику Windows. Отсутствие задания означает «выключено».</summary>
internal static class Autostart
{
    internal const string TaskName = @"AntiHeatGuard\AHG-Autostart";
    internal static readonly string[] TaskNames = [TaskName, "SysTempControl", "AntiHeatGuard"];

    internal static async Task<bool> IsEnabledAsync(CancellationToken token = default)
    {
        var current = await ReadAsync(TaskName, token).ConfigureAwait(false);
        if (current is not null) return current.Enabled;
        return (await ReadLegacyAsync(token).ConfigureAwait(false)).Any(task => task.Enabled);
    }

    /// <summary>Переезд не является командой включить автозапуск.</summary>
    internal static async Task ReconcileAsync(Action<string> log, CancellationToken token = default)
    {
        var exe = ScheduleIdentity.CurrentExecutable;
        if (exe is null) return;
        var current = await ReadAsync(TaskName, token).ConfigureAwait(false);
        // Современное задание имеет приоритет, в том числе если оно отключено в Windows.
        if (current is { Enabled: true } && !current.PointsTo(exe))
        {
            if (!ScheduleIdentity.CanReplace(current.Command, exe)) return;
            await RegisterAsync(exe, current.Definition, token).ConfigureAwait(false);
            log($"Автозапуск AHG перенесён с «{current.Command}» на «{exe}».");
        }

        // Повторяем очистку, если в прошлый раз запись прошла, а удаление старого задания — нет.
        var legacy = await ReadLegacyAsync(token).ConfigureAwait(false);
        if (current is null)
        {
            var source = legacy.FirstOrDefault(task => task.Enabled);
            if (source is null || !ScheduleIdentity.CanReplace(source.Command, exe)) return;
            await RegisterAsync(exe, null, token).ConfigureAwait(false);
            log($"Автозапуск AHG перенесён с «{source.Command}» на «{exe}».");
        }
        foreach (var task in legacy)
            await DeleteAsync(task.Name, token).ConfigureAwait(false);
    }

    internal static async Task<string?> SetAsync(bool enable, CancellationToken cancellationToken = default)
    {
        // Не перезаписываем неизвестное задание с совпавшим именем.
        var current = await ReadAsync(TaskName, cancellationToken).ConfigureAwait(false);
        var legacy = await ReadLegacyAsync(cancellationToken).ConfigureAwait(false);
        if (enable)
        {
            var exe = ScheduleIdentity.CurrentExecutable;
            if (exe is null) return "Не удалось определить путь к Anti Heat Guard.";
            await RegisterAsync(exe, null, cancellationToken).ConfigureAwait(false);
        }
        else if (current is not null)
            await DeleteAsync(TaskName, cancellationToken).ConfigureAwait(false);

        foreach (var task in legacy)
            await DeleteAsync(task.Name, cancellationToken).ConfigureAwait(false);
        return null;
    }

    private static async Task RegisterAsync(string exe, XElement? existing, CancellationToken token)
    {
        var xml = existing is null
            ? ScheduledTaskDefinition.Logon(TaskName, exe)
            : ScheduledTaskDefinition.MoveLogon(existing, exe);
        var result = await ScheduledTaskRunner.CreateFromXmlAsync(TaskName, xml, token).ConfigureAwait(false);
        if (result.ExitCode != 0) throw Failure(result);
        var saved = await ReadAsync(TaskName, token).ConfigureAwait(false);
        if (saved is not { Enabled: true } || !saved.PointsTo(exe))
            throw new IOException("Windows не подтвердила новый путь автозапуска AHG.");
    }

    private static async Task DeleteAsync(string name, CancellationToken token)
    {
        var result = await ScheduledTaskRunner.RunAsync(["/delete", "/tn", name, "/f"], token).ConfigureAwait(false);
        if (result.ExitCode != 0 && !ScheduleService.IsMissing(result.Output)) throw Failure(result);
    }

    private static async Task<List<LogonTask>> ReadLegacyAsync(CancellationToken token)
    {
        // Корневое задание AntiHeatGuard и папка \AntiHeatGuard имеют одинаковое имя.
        // Запрос папки по /tn может вернуть «Отказано в доступе» даже при отсутствии задания.
        var list = await ScheduledTaskRunner.RunAsync(["/query", "/fo", "CSV", "/nh"], token).ConfigureAwait(false);
        if (list.ExitCode != 0) throw Failure(list);
        var tasks = new List<LogonTask>();
        foreach (var name in TaskNames.Skip(1).Intersect(ScheduleIdentity.ParseTaskNames(list.Output), StringComparer.OrdinalIgnoreCase))
            if (await ReadAsync(name, token).ConfigureAwait(false) is { } task) tasks.Add(task);
        return tasks;
    }

    private static async Task<LogonTask?> ReadAsync(string name, CancellationToken token)
    {
        var result = await ScheduledTaskRunner.RunAsync(["/query", "/tn", name, "/xml"], token).ConfigureAwait(false);
        if (result.ExitCode != 0)
        {
            if (ScheduleService.IsMissing(result.Output)) return null;
            throw Failure(result);
        }

        var task = XElement.Parse(result.Output);
        var ns = task.Name.Namespace;
        var registration = task.Element(ns + "RegistrationInfo");
        var action = task.Element(ns + "Actions")?.Elements().SingleOrDefault();
        var trigger = task.Element(ns + "Triggers")?.Elements().SingleOrDefault();
        var command = action?.Element(ns + "Command")?.Value.Trim().Trim('"');
        var directory = action?.Element(ns + "WorkingDirectory")?.Value.Trim().Trim('"');
        if (action?.Name != ns + "Exec" || trigger?.Name != ns + "LogonTrigger"
            || command is null || !ScheduleIdentity.IsApplication(command)
            || name == TaskName && !ScheduledTaskDefinition.IsOurs(registration, name))
            throw new InvalidDataException($"Задание «{name}» не соответствует автозапуску AHG.");

        // schtasks опускает значения Enabled=true при экспорте.
        var enabled = (bool?)task.Element(ns + "Settings")?.Element(ns + "Enabled") != false
            && (bool?)trigger.Element(ns + "Enabled") != false;
        return new LogonTask(name, command, directory, enabled, task);
    }

    private static IOException Failure(ProcessResult result) =>
        new(string.IsNullOrWhiteSpace(result.Output) ? $"schtasks: код {result.ExitCode}" : result.Output);

    private sealed record LogonTask(string Name, string Command, string? Directory, bool Enabled, XElement Definition)
    {
        internal bool PointsTo(string exe) =>
            string.Equals(Command, exe, StringComparison.OrdinalIgnoreCase)
            && !string.IsNullOrEmpty(Directory)
            && string.Equals(Path.TrimEndingDirectorySeparator(Directory), Path.GetDirectoryName(exe),
                StringComparison.OrdinalIgnoreCase);
    }
}
