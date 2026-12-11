namespace SysTempControl;

public sealed class WidgetSettingsViewModel : ObservableObject
{
    private readonly SettingsActions _actions;
    private string _displayMode = "Tray";
    private string _widgetStyle = "Full";
    private bool _topMost = true;
    private bool _shadow = true;
    private bool _loading;

    internal WidgetSettingsViewModel(SettingsActions actions) => _actions = actions;

    public string DisplayMode
    {
        get => _displayMode;
        set
        {
            if (!SetProperty(ref _displayMode, value) || _loading) return;
            _actions.SetDisplayMode(value);
        }
    }

    public string WidgetStyle
    {
        get => _widgetStyle;
        set
        {
            if (!SetProperty(ref _widgetStyle, value) || _loading) return;
            _actions.SetWidgetStyle(value);
        }
    }

    public bool TopMost
    {
        get => _topMost;
        set
        {
            if (!SetProperty(ref _topMost, value) || _loading) return;
            _actions.SetTopMost(value);
        }
    }

    public bool Shadow
    {
        get => _shadow;
        set
        {
            if (!SetProperty(ref _shadow, value) || _loading) return;
            _actions.SetWidgetShadow(value);
        }
    }

    internal void Load(AppSettings settings)
    {
        _loading = true;
        DisplayMode = settings.Mode;
        WidgetStyle = settings.WidgetStyle switch
        {
            "CompactH" => "CompactHorizontal",
            "CompactV" => "CompactVertical",
            var style => style
        };
        TopMost = settings.WidgetTopMost;
        Shadow = settings.WidgetShadow;
        _loading = false;
    }
}
