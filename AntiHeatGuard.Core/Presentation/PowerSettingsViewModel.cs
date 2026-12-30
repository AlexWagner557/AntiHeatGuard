namespace SysTempControl;

public sealed class PowerSettingsViewModel : ObservableObject
{
    private readonly SettingsActions _actions;
    private string _shutdownMode = "0";
    private double _shutdownMinutes = 45;
    private string _awakeMode = "Default";
    private double _awakeMinutes = 45;
    private bool _overheatEnabled;
    private double _overheatTemp = 100;
    private double _overheatMinutes = 5;
    private bool _loading;

    internal PowerSettingsViewModel(SettingsActions actions) => _actions = actions;

    public string ShutdownMode
    {
        get => _shutdownMode;
        set
        {
            if (!SetProperty(ref _shutdownMode, value)) return;
            OnPropertyChanged(nameof(IsShutdownCustom));
            if (_loading) return;
            if (value == "Custom") _actions.SetShutdownTimer((int)ShutdownMinutes);
            else if (int.TryParse(value, out var minutes)) _actions.SetShutdownTimer(minutes);
        }
    }

    public double ShutdownMinutes
    {
        get => _shutdownMinutes;
        set
        {
            if (value is not (>= 1 and <= 1440)) return;
            if (!SetProperty(ref _shutdownMinutes, value) || _loading || ShutdownMode != "Custom") return;
            _actions.SetShutdownTimer((int)value);
        }
    }

    public bool IsShutdownCustom => ShutdownMode == "Custom";

    public string AwakeMode
    {
        get => _awakeMode;
        set
        {
            if (!SetProperty(ref _awakeMode, value)) return;
            OnPropertyChanged(nameof(IsAwakeCustom));
            if (_loading) return;
            _actions.SetKeepAwake(value == "Custom" ? $"M{(int)AwakeMinutes}" : value);
        }
    }

    public double AwakeMinutes
    {
        get => _awakeMinutes;
        set
        {
            if (value is not (>= 1 and <= 1440)) return;
            if (!SetProperty(ref _awakeMinutes, value) || _loading || AwakeMode != "Custom") return;
            _actions.SetKeepAwake($"M{(int)value}");
        }
    }

    public bool IsAwakeCustom => AwakeMode == "Custom";

    public bool OverheatEnabled
    {
        get => _overheatEnabled;
        set
        {
            if (SetProperty(ref _overheatEnabled, value)) ApplyOverheat();
        }
    }

    public double OverheatTemp
    {
        get => _overheatTemp;
        set
        {
            if (value is not (>= 50 and <= 115)) return;
            if (SetProperty(ref _overheatTemp, value)) ApplyOverheat();
        }
    }

    public double OverheatMinutes
    {
        get => _overheatMinutes;
        set
        {
            if (value is not (>= 1 and <= 60)) return;
            if (SetProperty(ref _overheatMinutes, value)) ApplyOverheat();
        }
    }

    internal void Load(AppSettings settings)
    {
        _loading = true;
        var power = settings.Power;
        ShutdownMinutes = power.ShutdownAt is { } shutdownAt
            ? Math.Max(1, (int)Math.Round((shutdownAt - DateTime.Now).TotalMinutes)) : 45;
        ShutdownMode = power.ShutdownAt is null ? "0"
            : ShutdownMinutes is 30 or 60 or 120 or 180 ? ShutdownMinutes.ToString() : "Custom";
        AwakeMinutes = power.KeepAwake is ['M', .. var digits]
            && int.TryParse(digits, out var parsed) ? parsed : 45;
        AwakeMode = power.KeepAwake is "Default" or "Indefinite" or "M30" or "M60" or "M120"
            ? power.KeepAwake : "Custom";
        OverheatEnabled = power.OverheatProtection;
        OverheatTemp = power.OverheatTemp;
        OverheatMinutes = power.OverheatSeconds / 60.0;
        _loading = false;
    }

    private void ApplyOverheat()
    {
        if (!_loading) _actions.SetOverheat(OverheatEnabled, (float)OverheatTemp, (int)Math.Round(OverheatMinutes * 60));
    }
}
