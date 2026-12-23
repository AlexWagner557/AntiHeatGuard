namespace SysTempControl;

/// <summary>Расписания, исполняемые Планировщиком заданий Windows даже при закрытом приложении.</summary>
public sealed class ScheduleSettings
{
    public bool DailyShutdownEnabled { get; set; }
    public string DailyShutdownTime { get; set; } = "04:00";
    public List<ScheduledProgram> Programs { get; set; } = [];

    /// <summary>Имена ранее созданных задач: позволяет удалить задания, убранные из списка.</summary>
    public List<string> ManagedProgramTasks { get; set; } = [];

    internal void DisableAll()
    {
        DailyShutdownEnabled = false;
        foreach (var program in Programs) program.Enabled = false;
    }
}

public sealed class ScheduledProgram
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = "";
    public string Path { get; set; } = "";
    public string Arguments { get; set; } = "";
    public string Time { get; set; } = "08:00";
    public bool Enabled { get; set; } = true;

    internal ScheduledProgram Clone() => new()
    {
        Id = Id,
        Name = Name,
        Path = Path,
        Arguments = Arguments,
        Time = Time,
        Enabled = Enabled
    };
}
