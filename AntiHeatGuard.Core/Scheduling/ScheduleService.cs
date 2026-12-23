namespace SysTempControl;

internal interface IScheduleService
{
    Task<string?> ApplyAsync(ScheduleSettings settings, CancellationToken cancellationToken = default);
    Task<string?> DeleteAllAsync(ScheduleSettings settings, CancellationToken cancellationToken = default);
}

/// <summary>Синхронизирует JSON-настройки с ежедневными задачами Планировщика Windows.</summary>
internal sealed class ScheduleService(Action<string> log) : IScheduleService
{
    private readonly SemaphoreSlim _gate = new(1);
    internal static readonly string ShutdownExecutable = Path.Combine(Environment.SystemDirectory, "shutdown.exe");
    internal const string ShutdownArguments = "/s /f /t 60";

    public async Task<string?> ApplyAsync(ScheduleSettings settings,
        CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var errors = new List<string>();
            if (await Autostart.RemoveLegacyAsync(cancellationToken).ConfigureAwait(false))
            {
                var migrationError = await Autostart.SetAsync(true, cancellationToken).ConfigureAwait(false);
                if (migrationError is not null) errors.Add($"Перенос автозапуска: {migrationError}");
            }
            await ApplyShutdown(settings, errors, cancellationToken).ConfigureAwait(false);

            var desired = settings.Programs.ToDictionary(program => ScheduleIdentity.ProgramTask(program.Id),
                StringComparer.OrdinalIgnoreCase);
            var managed = new List<string>();
            foreach (var name in settings.ManagedProgramTasks.Where(ScheduleIdentity.IsManagedProgramTask))
                if (!desired.ContainsKey(name) && !await Delete(name, errors, cancellationToken).ConfigureAwait(false))
                    managed.Add(name);
            foreach (var program in settings.Programs)
            {
                var name = ScheduleIdentity.ProgramTask(program.Id);
                if (!program.Enabled)
                {
                    if (!await Delete(name, errors, cancellationToken).ConfigureAwait(false)) managed.Add(name);
                    continue;
                }
                if (string.IsNullOrWhiteSpace(program.Path))
                {
                    errors.Add($"{program.Name}: не указан путь к программе");
                    continue;
                }

                var time = ScheduleTime.Normalize(program.Time, "08:00");
                var xml = ScheduledTaskDefinition.Daily(name, program.Path, program.Arguments, time, elevated: false);
                var result = await ScheduledTaskRunner.CreateFromXmlAsync(name, xml, cancellationToken)
                    .ConfigureAwait(false);
                if (result.ExitCode != 0) errors.Add($"{program.Name}: {result.Output}");
                else
                {
                    managed.Add(name);
                    log($"Расписание программы: {program.Name}, ежедневно в {time}");
                }
            }

            settings.ManagedProgramTasks = managed;
            return errors.Count == 0 ? null : string.Join(Environment.NewLine, errors);
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>Удаляет все задачи из папки AHG, включая автозапуск, не затрагивая чужие задачи.</summary>
    public async Task<string?> DeleteAllAsync(ScheduleSettings settings,
        CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            settings.DisableAll();
            var error = await ScheduledTaskCleanup.DeleteAsync(settings, ScheduledTaskRunner.RunAsync,
                cancellationToken).ConfigureAwait(false);
            if (error is null) log("Удаление заданий AHG подтверждено Планировщиком Windows");
            return error;
        }
        finally
        {
            _gate.Release();
        }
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
