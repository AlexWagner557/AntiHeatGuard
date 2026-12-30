namespace SysTempControl;

/// <summary>Синхронизирует JSON-настройки с ежедневными задачами Планировщика Windows.</summary>
internal sealed class ScheduleService(Action<string> log)
{
    private readonly SemaphoreSlim _gate = new(1);
    internal static readonly string ShutdownExecutable = Path.Combine(Environment.SystemDirectory, "shutdown.exe");
    internal const string ShutdownArguments = "/s /f /t 60";

    public Task<string?> ApplyAsync(ScheduleSettings settings, CancellationToken cancellationToken = default) =>
        SynchronizeAsync(settings, clear: false, cancellationToken);

    public Task<string?> DeleteAllAsync(ScheduleSettings settings, CancellationToken cancellationToken = default) =>
        SynchronizeAsync(settings, clear: true, cancellationToken);

    private async Task<string?> SynchronizeAsync(ScheduleSettings owner, bool clear, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (clear) owner.DisableAll();
        var snapshot = owner.Snapshot();
        await _gate.WaitAsync(token);
        try
        {
            // Захватываем намерение до ожидания, а итог предыдущей операции — только после него.
            snapshot.ManagedProgramTasks = owner.ManagedProgramTasks;
            snapshot.TrackPrograms();
            var attempted = snapshot.ManagedProgramTasks;
            owner.ManagedProgramTasks = [.. attempted];

            // Только снимок передаётся фоновому коду. Итог публикуется в контексте владельца.
            var error = clear
                ? await ScheduledTaskCleanup.DeleteAsync(snapshot, ScheduledTaskRunner.RunAsync, token)
                : await ApplySnapshotAsync(snapshot, token);
            var added = owner.ManagedProgramTasks.Except(attempted, StringComparer.OrdinalIgnoreCase);
            owner.ManagedProgramTasks = snapshot.ManagedProgramTasks.Union(added, StringComparer.OrdinalIgnoreCase).ToList();
            if (clear && error is null) log("Удаление заданий AHG подтверждено Планировщиком Windows");
            return error;
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task<string?> ApplySnapshotAsync(ScheduleSettings settings, CancellationToken token)
    {
        var errors = new List<string>();
        if (await Autostart.RemoveLegacyAsync(token).ConfigureAwait(false))
        {
            var migrationError = await Autostart.SetAsync(true, token).ConfigureAwait(false);
            if (migrationError is not null) errors.Add($"Перенос автозапуска: {migrationError}");
        }
        await ApplyShutdown(settings, errors, token).ConfigureAwait(false);

        var desired = settings.Programs.Where(program => program.Enabled)
            .ToDictionary(program => ScheduleIdentity.ProgramTask(program.Id), StringComparer.OrdinalIgnoreCase);
        var managed = new List<string>();
        foreach (var name in settings.ManagedProgramTasks)
        {
            // Исключаем имя из учёта только после подтверждённого удаления.
            if (desired.ContainsKey(name) || !await Delete(name, errors, token).ConfigureAwait(false))
                managed.Add(name);
        }
        foreach (var (name, program) in desired)
        {
            if (string.IsNullOrWhiteSpace(program.Path) || !ScheduleTime.TryParse(program.Time, out _))
            {
                errors.Add($"{program.Name}: проверьте путь и время запуска");
                continue;
            }

            var xml = ScheduledTaskDefinition.Daily(name, program.Path, program.Arguments, program.Time, elevated: false);
            var result = await ScheduledTaskRunner.CreateFromXmlAsync(name, xml, token).ConfigureAwait(false);
            if (result.ExitCode != 0) errors.Add($"{program.Name}: {result.Output}");
            else log($"Расписание программы: {program.Name}, ежедневно в {program.Time}");
        }

        settings.ManagedProgramTasks = managed;
        return errors.Count == 0 ? null : string.Join(Environment.NewLine, errors);
    }

    private async Task ApplyShutdown(ScheduleSettings settings, List<string> errors,
        CancellationToken cancellationToken)
    {
        var time = settings.DailyShutdownTime;
        if (!settings.DailyShutdownEnabled || !ScheduleTime.TryParse(time, out var clock))
        {
            if (settings.DailyShutdownEnabled) errors.Add("Ежедневное выключение: неверное время.");
            await Delete(ScheduleIdentity.ShutdownTask, errors, cancellationToken).ConfigureAwait(false);
            return;
        }

        var xml = ScheduledTaskDefinition.DailyShutdown(clock, DateTime.Now);
        var result = await ScheduledTaskRunner.CreateFromXmlAsync(
            ScheduleIdentity.ShutdownTask, xml, cancellationToken).ConfigureAwait(false);
        if (result.ExitCode != 0) errors.Add($"Ежедневное выключение: {result.Output}");
        else log($"Ежедневное выключение: предупреждение в {time} по местному времени, через 60 с выключение. Пропущенный запуск отменяется.");
    }

    private static async Task<bool> Delete(string name, List<string> errors, CancellationToken cancellationToken)
    {
        var result = await ScheduledTaskRunner.RunAsync(
            ["/delete", "/tn", name, "/f"], cancellationToken).ConfigureAwait(false);
        // Отсутствие задачи — уже требуемое состояние, а не ошибка синхронизации.
        if (result.ExitCode == 0 || IsMissing(result.Output)) return true;
        errors.Add($"{name}: {result.Output}");
        return false;
    }

    internal static bool IsMissing(string output) =>
        output.Contains("не существует", StringComparison.OrdinalIgnoreCase)
        || output.Contains("не найден", StringComparison.OrdinalIgnoreCase)
        || output.Contains("не удается найти", StringComparison.OrdinalIgnoreCase)
        || output.Contains("не удаётся найти", StringComparison.OrdinalIgnoreCase)
        || output.Contains("does not exist", StringComparison.OrdinalIgnoreCase)
        || output.Contains("cannot find", StringComparison.OrdinalIgnoreCase);
}
