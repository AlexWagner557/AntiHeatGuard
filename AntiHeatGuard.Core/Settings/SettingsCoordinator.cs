namespace SysTempControl;

/// <summary>Оба интерфейса применяют профиль и сверяют задания Windows в одном порядке.</summary>
internal sealed class SettingsCoordinator(AppSettings settings, SettingsStore store, Action<string> log)
{
    private readonly ScheduleService _schedules = new(log);
    private Task _pending = Task.CompletedTask;
    private bool _closing;

    // Чтение языка и создание файлов перевода синхронные, в том числе при первом запуске.
    internal static Task<(AppSettings Settings, Strings Strings)> LoadAsync(
        SettingsStore source, IDiagnosticLog diagnostics, bool selfTest = false) =>
        Task.Run(async () =>
        {
            var loaded = await source.LoadAsync().ConfigureAwait(false);
            if (!selfTest) RelocatePrograms(loaded.Schedules);
            diagnostics.SetEnabled(loaded.LoggingEnabled);
            var strings = Strings.Load(loaded.Language, diagnostics.Write);
            Strings.EnsureDefaultFiles(diagnostics.Write);
            return (loaded, strings);
        });

    internal Task<string?> SynchronizeStartupAsync() =>
        Enqueue(async () =>
        {
            if (store.ReadError is { } error) return error;
            string? startupError = null;
            try { await Autostart.ReconcileAsync(log); }
            catch (Exception ex) { startupError = $"AHG-Autostart: {ex.Message}"; }

            // Ошибка одного задания не блокирует остальные расписания.
            var scheduleError = await SynchronizeCoreAsync(clear: false);
            if (startupError is null) return scheduleError;
            return scheduleError is null ? startupError : startupError + Environment.NewLine + scheduleError;
        });

    internal Task<string?> SynchronizeAsync(bool clear = false) =>
        Enqueue(() => SynchronizeCoreAsync(clear));

    internal Task<string?> SetAutostartAsync(bool enabled) =>
        Enqueue(() => Autostart.SetAsync(enabled));

    internal Task<string?> ReplaceAsync(string? importPath, Action applyToSession) =>
        Enqueue(async () =>
        {
            var next = importPath is null
                ? new AppSettings { Language = settings.Language }
                : await SettingsTransfer.ImportAsync(importPath);
            if (importPath is null) SettingsNormalization.Apply(next);
            else await Task.Run(() => RelocatePrograms(next.Schedules));
            if (_closing) return null;

            next.Schedules.MergeManagedFrom(settings.Schedules);
            await store.RecoverAsync();
            if (_closing) return null;
            settings.CopyFrom(next);
            applyToSession();

            var failure = await SynchronizeCoreAsync(clear: false);
            if (failure is not null || importPath is not null) return failure;

            var error = await Autostart.SetAsync(true);
            if (error is not null) return error;
            return await Autostart.IsEnabledAsync() ? null : "AHG: autostart not confirmed.";
        });

    // Запросы приходят с UI-потока. Следующий профиль не замещает состояние прошлой операции.
    private Task<string?> Enqueue(Func<Task<string?>> action)
    {
        if (_closing) return Task.FromResult<string?>(null);
        var operation = RunAsync(_pending, action);
        _pending = operation;
        return operation;
    }

    private async Task<string?> RunAsync(Task previous, Func<Task<string?>> action)
    {
        await previous;
        try
        {
            var error = await action();
            if (error is not null) log(error);
            return error;
        }
        catch (Exception error)
        {
            log(error.Message);
            return error.Message;
        }
    }

    // Только при загрузке или импорте, до передачи профиля интерфейсу. Ручное редактирование не перехватываем.
    private static void RelocatePrograms(ScheduleSettings schedules)
    {
        if (ScheduleIdentity.CurrentExecutable is not { } exe) return;
        foreach (var program in schedules.Programs)
            if (ScheduleIdentity.CanReplace(program.Path, exe)) program.Path = exe;
    }

    private async Task<string?> SynchronizeCoreAsync(bool clear)
    {
        if (store.ReadError is { } error) return error;
        settings.Schedules.TrackPrograms();
        store.QueueSave(settings);
        await store.FlushAsync();

        var tracked = settings.Schedules.ManagedProgramTasks;
        var failure = clear
            ? await _schedules.DeleteAllAsync(settings.Schedules)
            : await _schedules.ApplyAsync(settings.Schedules);
        if (!tracked.SequenceEqual(settings.Schedules.ManagedProgramTasks, StringComparer.OrdinalIgnoreCase))
        {
            store.QueueSave(settings);
            await store.FlushAsync();
        }
        return failure;
    }

    internal async Task WaitForIdleAsync()
    {
        await _pending.ConfigureAwait(false);
        await ScheduledTaskRunner.WaitForIdleAsync().ConfigureAwait(false);
    }

    internal void StopAcceptingChanges() => _closing = true;
}
