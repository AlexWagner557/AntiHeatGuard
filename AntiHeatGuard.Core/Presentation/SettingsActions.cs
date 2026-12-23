namespace SysTempControl;

/// <summary>Команды приложения, используемые небольшими ViewModel страниц настроек.</summary>
internal sealed record SettingsActions(
    Action<string> ChangeLanguage,
    Action<bool> SetLogging,
    Action<string> SetDisplayMode,
    Action<string> SetWidgetStyle,
    Action<bool> SetTopMost,
    Action<bool> SetWidgetShadow,
    Action<int> SetShutdownTimer,
    Action<string> SetKeepAwake,
    Action<bool, float, int> SetOverheat,
    Action<bool> SetTransparency,
    Action<string> SetAccentTint,
    Action<bool> SetAccentOnly,
    Action<bool, string>? SetResources = null);
