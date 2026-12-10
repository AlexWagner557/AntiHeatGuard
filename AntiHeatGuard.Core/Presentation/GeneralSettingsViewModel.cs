namespace SysTempControl;

public sealed class GeneralSettingsViewModel : ObservableObject
{
    private readonly SettingsActions _actions;
    private string _language = "ru";
    private bool _loggingEnabled;
    private bool _loading;

    internal GeneralSettingsViewModel(SettingsActions actions) => _actions = actions;

    public string Language
    {
        get => _language;
        set
        {
            if (!SetProperty(ref _language, value) || _loading) return;
            _actions.ChangeLanguage(value);
        }
    }

    public bool LoggingEnabled
    {
        get => _loggingEnabled;
        set
        {
            if (!SetProperty(ref _loggingEnabled, value) || _loading) return;
            _actions.SetLogging(value);
        }
    }

    internal void Load(AppSettings settings)
    {
        _loading = true;
        Language = settings.Language;
        LoggingEnabled = settings.LoggingEnabled;
        _loading = false;
    }
}
