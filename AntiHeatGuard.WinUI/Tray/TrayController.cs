using Microsoft.UI.Xaml.Controls;
using SysTempControl;
using System.Windows.Input;

namespace AntiHeatGuard.WinUI;

/// <summary>Меню трея, профили охлаждения и быстрые настройки питания.</summary>
internal sealed class TrayController : IDisposable
{
    private readonly MenuFlyout _menu;
    private readonly TrayIconCollection _icons;
    private readonly TrayMenuCommands _commands;
    private readonly Strings _strings;
    private readonly UiStallMonitor _uiDiagnostics;
    internal TrayWidgetMenu Temperature { get; }
    internal TrayWidgetMenu Resources { get; }
    private readonly List<(string Name, ToggleMenuFlyoutItem Item)> _modeItems = [];
    private readonly List<(string Mode, ToggleMenuFlyoutItem Item)> _awakeItems = [];
    private MenuFlyoutSubItem? _modeParent;
    private MenuFlyoutSubItem? _shutdownParent;
    private MenuFlyoutItem? _cancelTimer;
    private bool _built;

    internal TrayController(TrayMenuCommands commands, Strings strings, UiStallMonitor uiDiagnostics)
    {
        _commands = commands;
        _strings = strings;
        _uiDiagnostics = uiDiagnostics;
        NativeMenuTheme.ApplySystem();
        _menu = new MenuFlyout();
        Resources = new TrayWidgetMenu(strings, "ui.resources", commands.ToggleResources, commands.SelectItem);
        Temperature = new TrayWidgetMenu(strings, "menu.temperature", commands.ToggleTemperature, commands.SelectItem);
        _menu.Items.Add(Resources.Menu);
        _menu.Items.Add(Temperature.Menu);
        _menu.Items.Add(new MenuFlyoutSeparator());
        _icons = new TrayIconCollection(_menu, uiDiagnostics);
    }

    internal void Update(IReadOnlyList<SensorReading> readings, IReadOnlyList<FanReading> fans,
        AppSettings settings, string appliedMode)
    {
        using var scope = _uiDiagnostics.Measure("Tray.Update");
        if (!_built)
        {
            BuildMenu(settings, appliedMode);
            _built = true;
        }

        Resources.SetEnabled(settings.ResourcesEnabled);
        Temperature.SetEnabled(settings.Mode != "Tray");
        UpdateModeItems(appliedMode);
        UpdatePowerItems(settings.Power);
        _icons.Update(readings, fans, settings.Mode);
    }

    private void BuildMenu(AppSettings settings, string appliedMode)
    {
        AddFanModes(settings, appliedMode);
        AddPowerQuick(settings.Power);

        _menu.Items.Add(new MenuFlyoutSeparator());
        _menu.Items.Add(new MenuFlyoutItem
        {
            Text = _strings.T("menu.settings"),
            Command = new SimpleCommand(_commands.OpenWindow)
        });
        _menu.Items.Add(new MenuFlyoutItem
        {
            Text = _strings.T("menu.exit"),
            Command = new SimpleCommand(_commands.Exit)
        });
    }

    private void AddFanModes(AppSettings settings, string appliedMode)
    {
        if (_commands.SelectFanMode is not { } selectMode) return;
        var choices = settings.Profiles.Select(profile => (profile.Name, _strings.ModeName(profile.Name))).ToList();
        if (choices.Count == 0) return;

        _modeParent = new MenuFlyoutSubItem
        {
            Text = _strings.T("menu.modeCurrent", _strings.ModeName(appliedMode))
        };
        foreach (var (name, label) in choices)
        {
            var item = Toggle(label, appliedMode == name, () => selectMode(name));
            _modeItems.Add((name, item));
            _modeParent.Items.Add(item);
        }
        _menu.Items.Add(_modeParent);
    }

    private void AddPowerQuick(PowerSettings power)
    {
        _menu.Items.Add(new MenuFlyoutSeparator());
        _shutdownParent = new MenuFlyoutSubItem { Text = ShutdownLabel(power) };
        (string Label, int Minutes)[] delays =
        [
            (_strings.T("power.minutes", 30), 30),
            (_strings.T("power.hours", 1), 60),
            (_strings.T("power.hours", 2), 120),
            (_strings.T("power.hours", 3), 180)
        ];
        foreach (var (label, minutes) in delays)
            _shutdownParent.Items.Add(new MenuFlyoutItem
            {
                Text = label,
                Command = new SimpleCommand(() => _commands.SetShutdownTimer(minutes))
            });
        _shutdownParent.Items.Add(new MenuFlyoutSeparator());
        _cancelTimer = new MenuFlyoutItem
        {
            Text = _strings.T("power.cancelTimer"),
            IsEnabled = power.ShutdownAt is not null,
            Command = new SimpleCommand(() => _commands.SetShutdownTimer(0))
        };
        _shutdownParent.Items.Add(_cancelTimer);
        _menu.Items.Add(_shutdownParent);

        var keepAwake = new MenuFlyoutSubItem { Text = _strings.T("power.keepAwake") };
        (string Label, string Mode)[] modes =
        [
            (_strings.T("power.keepDefault"), "Default"),
            (_strings.T("power.minutes", 30), "M30"),
            (_strings.T("power.hours", 1), "M60"),
            (_strings.T("power.hours", 2), "M120"),
            (_strings.T("power.indefinite"), "Indefinite")
        ];
        foreach (var (label, mode) in modes)
        {
            var item = Toggle(label, power.KeepAwake == mode, () => _commands.SetKeepAwake(mode));
            _awakeItems.Add((mode, item));
            keepAwake.Items.Add(item);
        }
        _menu.Items.Add(keepAwake);
    }

    private void UpdateModeItems(string appliedMode)
    {
        if (_modeParent is not null)
        {
            var text = _strings.T("menu.modeCurrent", _strings.ModeName(appliedMode));
            if (_modeParent.Text != text) _modeParent.Text = text;
        }
        foreach (var (name, item) in _modeItems)
        {
            var isChecked = appliedMode == name;
            if (item.IsChecked != isChecked) item.IsChecked = isChecked;
        }
    }

    private void UpdatePowerItems(PowerSettings power)
    {
        if (_shutdownParent is not null)
        {
            var text = ShutdownLabel(power);
            if (_shutdownParent.Text != text) _shutdownParent.Text = text;
        }
        if (_cancelTimer is not null)
        {
            var enabled = power.ShutdownAt is not null;
            if (_cancelTimer.IsEnabled != enabled) _cancelTimer.IsEnabled = enabled;
        }
        foreach (var (mode, item) in _awakeItems)
        {
            var isChecked = power.KeepAwake == mode;
            if (item.IsChecked != isChecked) item.IsChecked = isChecked;
        }
    }

    private string ShutdownLabel(PowerSettings power) => power.ShutdownAt is { } at
        ? _strings.T("power.shutdownAt", at.ToString("HH:mm"))
        : _strings.T("power.shutdown");

    internal static ToggleMenuFlyoutItem Toggle(string label, bool isChecked, Action select) => new()
    {
        Text = label,
        IsChecked = isChecked,
        Command = new SimpleCommand(select)
    };

    public void Dispose()
    {
        _icons.Dispose();
        Resources.Dispose();
        Temperature.Dispose();
    }

    private sealed class SimpleCommand(Action action) : ICommand
    {
        public event EventHandler? CanExecuteChanged { add { } remove { } }
        public bool CanExecute(object? parameter) => true;
        public void Execute(object? parameter) => action();
    }
}

internal sealed record TrayMenuCommands(
    Action ToggleResources,
    Action ToggleTemperature,
    Action<IDisplayRow, bool> SelectItem,
    Action<string>? SelectFanMode,
    Action<int> SetShutdownTimer,
    Action<string> SetKeepAwake,
    Action OpenWindow,
    Action Exit);
