namespace SysTempControl;

/// <summary>Состояние редактора заданий; UI только отображает элементы и передаёт ввод.</summary>
internal sealed class ScheduleEditorState
{
    internal ScheduleEditorState(IEnumerable<ScheduledProgram> programs)
    {
        Items = programs.Select(program => program.Clone()).ToList();
        NormalizeIds();
        CurrentIndex = Items.Count > 0 ? 0 : -1;
    }

    internal List<ScheduledProgram> Items { get; }
    internal int CurrentIndex { get; set; }
    internal ScheduledProgram? Current => CurrentIndex >= 0 && CurrentIndex < Items.Count
        ? Items[CurrentIndex] : null;

    internal ScheduledProgram Add()
    {
        var program = new ScheduledProgram { Name = $"Задание {Items.Count + 1}" };
        Items.Add(program);
        CurrentIndex = Items.Count - 1;
        return program;
    }

    internal void DeleteCurrent()
    {
        if (Current is null) return;
        Items.RemoveAt(CurrentIndex);
        CurrentIndex = Items.Count == 0 ? -1 : Math.Min(CurrentIndex, Items.Count - 1);
    }

    internal IReadOnlyList<ScheduledProgram>? Complete()
    {
        if (Items.Any(program => string.IsNullOrWhiteSpace(program.Name)
                || string.IsNullOrWhiteSpace(program.Path)
                || !ScheduleTime.TryParse(program.Time, out _))) return null;
        return Items.Select(program => program.Clone()).ToArray();
    }

    private void NormalizeIds()
    {
        var used = new HashSet<string>(StringComparer.Ordinal);
        foreach (var program in Items)
        {
            if (string.IsNullOrWhiteSpace(program.Id) || !used.Add(program.Id))
                program.Id = Guid.NewGuid().ToString("N");
        }
    }
}
