namespace SysTempControl;

/// <summary>Удаление с повторным чтением Планировщика, в том числе для заданий из прошлых профилей.</summary>
internal static class ScheduledTaskCleanup
{
    internal static async Task<string?> DeleteAsync(ScheduleSettings settings,
        Func<IEnumerable<string>, CancellationToken, Task<ProcessResult>> run, CancellationToken token)
    {
        var errors = new List<string>();
        var candidates = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { ScheduleIdentity.ShutdownTask };
        candidates.UnionWith(Autostart.TaskNames);
        candidates.UnionWith(settings.ManagedProgramTasks.Where(ScheduleIdentity.IsManagedProgramTask));
        candidates.UnionWith(settings.Programs.Select(p => ScheduleIdentity.ProgramTask(p.Id)));
        candidates.UnionWith(await ReadTasksAsync().ConfigureAwait(false));

        var pending = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var name in candidates)
        {
            var result = await run(["/delete", "/tn", name, "/f"], token).ConfigureAwait(false);
            if (result.ExitCode == 0 || ScheduleService.IsMissing(result.Output)) continue;
            errors.Add($"{name}: {result.Output} ({result.ExitCode})");
            pending.Add(name);
        }

        foreach (var name in await ReadTasksAsync().ConfigureAwait(false))
            if (pending.Add(name)) errors.Add($"{name}: task still registered");

        settings.ManagedProgramTasks = pending.Where(ScheduleIdentity.IsManagedProgramTask).ToList();
        return errors.Count == 0 ? null : string.Join(Environment.NewLine, errors.Distinct());

        async Task<IReadOnlyList<string>> ReadTasksAsync()
        {
            // /tn задаёт имя задания, поэтому фильтруем CSV по полным именам заданий AHG.
            var result = await run(["/query", "/fo", "CSV", "/nh"], token).ConfigureAwait(false);
            if (result.ExitCode == 0) return ScheduleIdentity.ParseTaskNames(result.Output);
            errors.Add($"schtasks /query: {result.Output} ({result.ExitCode})");
            return [];
        }
    }
}
