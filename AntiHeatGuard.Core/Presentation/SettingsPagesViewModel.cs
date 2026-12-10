namespace SysTempControl;

/// <summary>Корневой составной ViewModel без собственной бизнес-логики.</summary>
public sealed class SettingsPagesViewModel
{
    internal SettingsPagesViewModel(AppSettings settings, SettingsActions actions)
    {
        General = new GeneralSettingsViewModel(actions);
        Widget = new WidgetSettingsViewModel(actions);
        Power = new PowerSettingsViewModel(actions);
        Appearance = new AppearanceSettingsViewModel(actions);
        Load(settings);
    }

    public GeneralSettingsViewModel General { get; }
    public WidgetSettingsViewModel Widget { get; }
    public PowerSettingsViewModel Power { get; }
    public AppearanceSettingsViewModel Appearance { get; }

    internal void Load(AppSettings settings)
    {
        General.Load(settings);
        Widget.Load(settings);
        Power.Load(settings);
        Appearance.Load(settings);
    }
}
