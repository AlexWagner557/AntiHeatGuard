namespace SysTempControl;

public sealed class AppearanceSettingsViewModel : ObservableObject
{
    private readonly SettingsActions _actions;
    private bool _transparency = true;
    private string _accent = "";
    private bool _accentOnly;
    private bool _loading;

    internal AppearanceSettingsViewModel(SettingsActions actions) => _actions = actions;

    public bool Transparency
    {
        get => _transparency;
        set
        {
            if (!SetProperty(ref _transparency, value) || _loading) return;
            _actions.SetTransparency(value);
        }
    }

    public string Accent
    {
        get => _accent;
        set
        {
            if (!SetProperty(ref _accent, value) || _loading) return;
            _actions.SetAccentTint(value);
        }
    }

    public bool AccentOnly
    {
        get => _accentOnly;
        set
        {
            if (!SetProperty(ref _accentOnly, value) || _loading) return;
            _actions.SetAccentOnly(value);
        }
    }

    internal void Load(AppSettings settings)
    {
        _loading = true;
        Transparency = settings.UiTransparency;
        Accent = settings.UiAccent;
        AccentOnly = settings.UiAccentOnly;
        _loading = false;
    }
}
