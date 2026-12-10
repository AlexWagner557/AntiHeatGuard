namespace SysTempControl;

/// <summary>Состав, приоритет и валидация групп программ вне UI.</summary>
internal sealed class GroupsEditorState
{
    private readonly IReadOnlyList<string> _modeNames;

    internal GroupsEditorState(IReadOnlyList<ProfileGroup> groups, IReadOnlyList<CoolingProfile> profiles,
        IReadOnlyList<StaticPreset> presets)
    {
        Items = groups.Select(Clone).ToList();
        _modeNames = profiles.Select(profile => profile.Name)
            .Concat(presets.Select(preset => preset.Name)).ToArray();
    }

    internal List<ProfileGroup> Items { get; }
    private string DefaultMode => _modeNames.Count > 0 ? _modeNames[0] : "";
    internal int CurrentIndex { get; set; } = -1;
    internal ProfileGroup? Current => CurrentIndex >= 0 && CurrentIndex < Items.Count
        ? Items[CurrentIndex] : null;

    internal ProfileGroup Add()
    {
        var group = new ProfileGroup
        {
            Name = UniqueName("Новая группа"),
            ProfileName = DefaultMode,
            Programs = []
        };
        Items.Add(group);
        CurrentIndex = Items.Count - 1;
        return group;
    }

    internal int DeleteCurrent()
    {
        if (Current is null) return -1;
        var removed = CurrentIndex;
        Items.RemoveAt(removed);
        CurrentIndex = Items.Count == 0 ? -1 : Math.Min(removed, Items.Count - 1);
        return CurrentIndex;
    }

    internal int MoveCurrent(int delta)
    {
        var target = CurrentIndex + delta;
        if (Current is null || target < 0 || target >= Items.Count) return CurrentIndex;
        (Items[CurrentIndex], Items[target]) = (Items[target], Items[CurrentIndex]);
        CurrentIndex = target;
        return target;
    }

    internal List<ProfileGroup> Complete()
    {
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (var index = 0; index < Items.Count; index++)
        {
            var name = Items[index].Name.Trim();
            if (name.Length == 0) name = $"Группа {index + 1}";
            if (!used.Add(name))
            {
                var suffix = 2;
                string candidate;
                do candidate = $"{name} ({suffix++})";
                while (!used.Add(candidate));
                name = candidate;
            }
            Items[index].Name = name;
            if (!_modeNames.Contains(Items[index].ProfileName))
                Items[index].ProfileName = DefaultMode;
        }
        return Items.Select(Clone).ToList();
    }

    internal static ProfileGroup Clone(ProfileGroup source) => new()
    {
        Name = source.Name,
        ProfileName = source.ProfileName,
        Programs = new List<string>(source.Programs ?? [])
    };

    private string UniqueName(string baseName)
    {
        var names = new HashSet<string>(Items.Select(group => group.Name), StringComparer.OrdinalIgnoreCase);
        if (!names.Contains(baseName)) return baseName;
        for (var number = 2; ; number++)
        {
            var candidate = $"{baseName} {number}";
            if (!names.Contains(candidate)) return candidate;
        }
    }
}
