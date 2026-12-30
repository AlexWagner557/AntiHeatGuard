namespace SysTempControl;

/// <summary>Состояние редактора динамических профилей без зависимости от ContentDialog.</summary>
internal sealed class ProfilesEditorState
{
    internal ProfilesEditorState(IReadOnlyList<CoolingProfile> profiles)
    {
        Items = profiles.Select(Clone).ToList();
        if (Items.Count == 0) Items = ProfileLibrary.Defaults();
    }

    internal List<CoolingProfile> Items { get; private set; }
    internal int CurrentIndex { get; set; } = -1;
    internal CoolingProfile? Current => CurrentIndex >= 0 && CurrentIndex < Items.Count
        ? Items[CurrentIndex] : null;

    internal CoolingProfile AddCopy()
    {
        var source = Current ?? Items[0];
        var copy = Clone(source);
        copy.Name = UniqueName("Новый режим");
        Items.Add(copy);
        CurrentIndex = Items.Count - 1;
        return copy;
    }

    internal int DeleteCurrent()
    {
        if (Items.Count <= 1 || Current is null) return CurrentIndex;
        var removed = CurrentIndex;
        Items.RemoveAt(removed);
        CurrentIndex = Math.Min(removed, Items.Count - 1);
        return CurrentIndex;
    }

    internal List<CoolingProfile> Complete()
    {
        foreach (var profile in Items) Normalize(profile);
        ProfileLibrary.NormalizeNames(Items);
        return Items.Select(Clone).ToList();
    }

    internal static void Normalize(CoolingProfile profile)
    {
        if (profile.FullSpeedTemp <= profile.EnterTemp) profile.FullSpeedTemp = profile.EnterTemp + 5;
        if (profile.MinPercent < profile.BaselinePercent) profile.MinPercent = profile.BaselinePercent;
        if (profile.MaxPercent < profile.MinPercent) profile.MaxPercent = profile.MinPercent;
        profile.DropConfirmSeconds = Math.Clamp(profile.DropConfirmSeconds, 0, 120);
        profile.RampUpSeconds = Math.Clamp(profile.RampUpSeconds, 0, 600);
        profile.RampDownSeconds = Math.Clamp(profile.RampDownSeconds, 0, 600);
        profile.EasingCurve = EasingFunctions.Normalize(profile.EasingCurve);
    }

    internal static CoolingProfile Clone(CoolingProfile source) => new()
    {
        Name = source.Name,
        EnterTemp = source.EnterTemp,
        FullSpeedTemp = source.FullSpeedTemp,
        MinPercent = source.MinPercent,
        MaxPercent = source.MaxPercent,
        BaselinePercent = source.BaselinePercent,
        ArmSeconds = source.ArmSeconds,
        DropConfirmSeconds = source.DropConfirmSeconds,
        ReleaseSeconds = source.ReleaseSeconds,
        RampUpSeconds = source.RampUpSeconds,
        RampDownSeconds = source.RampDownSeconds,
        EasingCurve = EasingFunctions.Normalize(source.EasingCurve),
        CpuBoostEnabled = source.CpuBoostEnabled,
        GpuBoostEnabled = source.GpuBoostEnabled
    };

    private string UniqueName(string baseName)
    {
        var names = new HashSet<string>(Items.Select(profile => profile.Name), StringComparer.OrdinalIgnoreCase);
        if (!names.Contains(baseName)) return baseName;
        for (var number = 2; ; number++)
        {
            var candidate = $"{baseName} {number}";
            if (!names.Contains(candidate)) return candidate;
        }
    }
}
