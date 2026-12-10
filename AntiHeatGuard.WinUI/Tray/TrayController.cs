using H.NotifyIcon;
using Microsoft.UI.Xaml.Controls;
using SysTempControl;
using System.Security.Cryptography;
using System.Text;
using System.Windows.Input;

namespace AntiHeatGuard.WinUI;

/// <summary>Трей и быстрые настройки, повторяющие прежнюю WinForms-версию.</summary>
internal sealed class TrayController : IDisposable
{
    private readonly MenuFlyout _menu;
    private readonly Dictionary<string, RowIcon> _rowIcons = [];
    private TaskbarIcon? _tray;
    private readonly TrayMenuCommands _commands;
    private readonly Strings _strings;
    private readonly List<ToggleMenuFlyoutItem> _sensorItems = [];
    private readonly List<ToggleMenuFlyoutItem> _fanItems = [];
    private readonly List<ToggleMenuFlyoutItem> _ruleItems = [];
    private readonly List<(string Name, ToggleMenuFlyoutItem Item)> _modeItems = [];
    private readonly List<(string Mode, ToggleMenuFlyoutItem Item)> _awakeItems = [];
    private MenuFlyoutSubItem? _modeParent;
    private MenuFlyoutSubItem? _shutdownParent;
    private MenuFlyoutItem? _cancelTimer;
    private bool _built;
    private RenderedIcon? _icon;

    internal TrayController(TrayMenuCommands commands, Strings strings)
    {
        _commands = commands;
        _strings = strings;
        NativeMenuTheme.ApplySystem();
        _menu = new MenuFlyout();
    }

    internal void Update(IReadOnlyList<SensorReading> readings, IReadOnlyList<FanReading> fans,
        AppSettings settings, string appliedMode)
    {
        if (!_built)
        {
            BuildMenu(readings, fans, settings, appliedMode);
            _built = true;
        }

        UpdateSensorItems(readings);
        UpdateFanItems(fans);
        UpdateRuleItems(readings, fans, settings.FanRules);
        UpdateModeItems(settings, appliedMode);
        UpdatePowerItems(settings.Power);
        UpdateIconsAndTooltips(readings, fans, settings.Mode);
    }

    private void BuildMenu(IReadOnlyList<SensorReading> readings, IReadOnlyList<FanReading> fans,
        AppSettings settings, string appliedMode)
    {
        foreach (var reading in readings)
        {
            var item = Toggle(reading.DisplayName, reading.Enabled,
                () => _commands.SelectSensor(reading, !reading.Enabled));
            _sensorItems.Add(item);
            _menu.Items.Add(item);
        }

        AddFans(readings, fans, settings.FanRules);
        AddFanModes(settings, fans, appliedMode);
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

    private void AddFans(IReadOnlyList<SensorReading> readings, IReadOnlyList<FanReading> fans,
        IReadOnlyList<FanRule> rules)
    {
        if (fans.Count == 0) return;
        _menu.Items.Add(new MenuFlyoutSeparator());
        var parent = new MenuFlyoutSubItem { Text = _strings.T("menu.fans") };
        foreach (var fan in fans)
        {
            var item = Toggle(fan.DisplayName, fan.Enabled,
                () => _commands.SelectFan(fan, !fan.Enabled));
            _fanItems.Add(item);
            parent.Items.Add(item);
        }

        var boostRules = rules.Where(rule => fans.Any(fan => fan.Id == rule.FanId && fan.Controllable)).ToArray();
        if (boostRules.Length > 0)
        {
            parent.Items.Add(new MenuFlyoutSeparator());
            foreach (var rule in boostRules)
            {
                var fan = fans.First(fan => fan.Id == rule.FanId);
                var sensor = readings.FirstOrDefault(reading => reading.Id == rule.SensorId);
                var label = RuleLabel(fan, sensor, rule);
                var item = Toggle(label, rule.Enabled,
                    () => _commands.SetRuleBoost(rule, !rule.Enabled));
                _ruleItems.Add(item);
                parent.Items.Add(item);
            }
        }
        _menu.Items.Add(parent);
    }

    private void AddFanModes(AppSettings settings, IReadOnlyList<FanReading> fans, string appliedMode)
    {
        var choices = settings.Profiles.Select(profile => (profile.Name, _strings.ModeName(profile.Name))).ToList();
        if (fans.Any(fan => fan.Controllable))
            choices.AddRange(settings.StaticPresets.Select(preset =>
                (preset.Name, $"{_strings.ModeName(preset.Name)} {_strings.T("menu.fixedTag")}")));
        if (choices.Count == 0) return;

        _modeParent = new MenuFlyoutSubItem
        {
            Text = _strings.T("menu.modeCurrent", _strings.ModeName(appliedMode))
        };
        foreach (var (name, label) in choices)
        {
            var item = Toggle(label, appliedMode == name, () => _commands.SelectFanMode(name));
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

    private void UpdateSensorItems(IReadOnlyList<SensorReading> readings)
    {
        var labels = new Dictionary<string, int>(StringComparer.Ordinal);
        for (var i = 0; i < readings.Count && i < _sensorItems.Count; i++)
        {
            var reading = readings[i];
            var occurrence = labels.GetValueOrDefault(reading.DisplayName) + 1;
            labels[reading.DisplayName] = occurrence;
            var label = occurrence == 1 ? reading.DisplayName : $"{reading.DisplayName} ({occurrence})";
            if (reading.Temperature is not null)
                label = $"{label} — {reading.TemperatureText}";
            _sensorItems[i].Text = label;
            _sensorItems[i].IsChecked = reading.Enabled;
        }
    }

    private void UpdateFanItems(IReadOnlyList<FanReading> fans)
    {
        for (var i = 0; i < fans.Count && i < _fanItems.Count; i++)
            _fanItems[i].IsChecked = fans[i].Enabled;
    }

    private void UpdateRuleItems(IReadOnlyList<SensorReading> readings, IReadOnlyList<FanReading> fans,
        IReadOnlyList<FanRule> rules)
    {
        var boostRules = rules.Where(rule => fans.Any(fan => fan.Id == rule.FanId && fan.Controllable)).ToArray();
        for (var i = 0; i < boostRules.Length && i < _ruleItems.Count; i++)
        {
            var rule = boostRules[i];
            var fan = fans.First(fan => fan.Id == rule.FanId);
            var sensor = readings.FirstOrDefault(reading => reading.Id == rule.SensorId);
            _ruleItems[i].Text = RuleLabel(fan, sensor, rule);
            _ruleItems[i].IsChecked = rule.Enabled;
        }
    }

    private void UpdateModeItems(AppSettings settings, string appliedMode)
    {
        if (_modeParent is not null)
            _modeParent.Text = _strings.T("menu.modeCurrent", _strings.ModeName(appliedMode));
        foreach (var (name, item) in _modeItems)
            item.IsChecked = appliedMode == name;
    }

    private void UpdatePowerItems(PowerSettings power)
    {
        if (_shutdownParent is not null)
            _shutdownParent.Text = ShutdownLabel(power);
        if (_cancelTimer is not null)
            _cancelTimer.IsEnabled = power.ShutdownAt is not null;
        foreach (var (mode, item) in _awakeItems)
            item.IsChecked = power.KeepAwake == mode;
    }

    private void UpdateIconsAndTooltips(IReadOnlyList<SensorReading> readings,
        IReadOnlyList<FanReading> fans, string mode)
    {
        var rows = readings.Cast<IDisplayRow>().Concat(fans).ToArray();
        IDisplayRow[] wanted = mode == "Widget" || rows.Length == 0
            ? []
            : rows.Where(row => row.Enabled).ToArray();
        if (mode != "Widget" && wanted.Length == 0 && rows.Length > 0)
            wanted = [rows[0]];

        var wantedByKey = wanted.ToDictionary(RowKey, row => row, StringComparer.Ordinal);
        foreach (var key in _rowIcons.Keys.Where(key => !wantedByKey.ContainsKey(key)).ToArray())
        {
            _rowIcons[key].Dispose();
            _rowIcons.Remove(key);
        }
        foreach (var (key, row) in wantedByKey)
        {
            if (!_rowIcons.TryGetValue(key, out var icon))
            {
                icon = new RowIcon(key, _menu);
                _rowIcons.Add(key, icon);
            }
            icon.Refresh(row);
        }

        if (wanted.Length > 0)
        {
            RemoveFallbackIcon();
            return;
        }

        EnsureFallbackIcon(rows.Where(row => row.Enabled).ToArray());
    }

    private void EnsureFallbackIcon(IReadOnlyList<IDisplayRow> visibleRows)
    {
        _tray ??= new TaskbarIcon
        {
            Id = StableId("fallback"),
            ContextFlyout = _menu,
            ContextMenuMode = ContextMenuMode.PopupMenu
        };
        _icon ??= TrayIconRenderer.CreateThermometer();
        _tray.Icon = _icon.Icon;
        _tray.ToolTipText = LimitTooltip(visibleRows.Count == 0
            ? "Anti Heat Guard"
            : string.Join("  ", visibleRows.Select(row => $"{row.ShortName} {row.ValueText}")));
        if (!_tray.IsCreated) _tray.ForceCreate();
    }

    private void RemoveFallbackIcon()
    {
        _tray?.Dispose();
        _tray = null;
        _icon?.Dispose();
        _icon = null;
    }

    private static string RowKey(IDisplayRow row) => row switch
    {
        SensorReading sensor => $"sensor:{sensor.Id}",
        FanReading fan => $"fan:{fan.Id}",
        _ => $"row:{row.DisplayName}"
    };

    private static Guid StableId(string key) =>
        new(MD5.HashData(Encoding.UTF8.GetBytes($"AntiHeatGuard.WinUI.{key}")).AsSpan(0, 16));

    private static string LimitTooltip(string text)
    {
        const int limit = 127;
        if (text.Length <= limit) return text;
        var length = char.IsHighSurrogate(text[limit - 1]) && char.IsLowSurrogate(text[limit])
            ? limit - 1 : limit;
        return text[..length];
    }

    private string ShutdownLabel(PowerSettings power) => power.ShutdownAt is { } at
        ? _strings.T("power.shutdownAt", at.ToString("HH:mm"))
        : _strings.T("power.shutdown");

    private static string RuleLabel(FanReading fan, SensorReading? sensor, FanRule rule) =>
        $"{fan.DisplayName}: {sensor?.ShortName ?? "?"} > {rule.EnterTemp:F0}° → " +
        $"{rule.MinPercent:F0}-{rule.MaxPercent:F0}%";

    private static ToggleMenuFlyoutItem Toggle(string label, bool isChecked, Action select) => new()
    {
        Text = label,
        IsChecked = isChecked,
        Command = new SimpleCommand(select)
    };

    public void Dispose()
    {
        foreach (var icon in _rowIcons.Values) icon.Dispose();
        _rowIcons.Clear();
        RemoveFallbackIcon();
    }

    private sealed class RowIcon : IDisposable
    {
        private readonly TaskbarIcon _tray;
        private RenderedIcon? _icon;
        private string? _label;
        private System.Drawing.Color _color;

        internal RowIcon(string key, MenuFlyout menu)
        {
            _tray = new TaskbarIcon
            {
                Id = StableId(key),
                ContextFlyout = menu,
                ContextMenuMode = ContextMenuMode.PopupMenu
            };
        }

        internal void Refresh(IDisplayRow row)
        {
            var color = TrayIconRenderer.ColorFor(row.Value, row.Thresholds);
            if (_label != row.IconLabel || _color != color)
            {
                var next = TrayIconRenderer.Create(row.IconLabel, color);
                var previous = _icon;
                _icon = next;
                _tray.Icon = next.Icon;
                previous?.Dispose();
                _label = row.IconLabel;
                _color = color;
            }

            _tray.ToolTipText = LimitTooltip($"{row.DisplayName}: {row.ValueText}");
            if (!_tray.IsCreated) _tray.ForceCreate();
        }

        public void Dispose()
        {
            _tray.Dispose();
            _icon?.Dispose();
        }
    }

    private sealed class SimpleCommand(Action action) : ICommand
    {
        public event EventHandler? CanExecuteChanged { add { } remove { } }
        public bool CanExecute(object? parameter) => true;
        public void Execute(object? parameter) => action();
    }
}

internal sealed record TrayMenuCommands(
    Action<SensorReading, bool> SelectSensor,
    Action<FanReading, bool> SelectFan,
    Action<FanRule, bool> SetRuleBoost,
    Action<string> SelectFanMode,
    Action<int> SetShutdownTimer,
    Action<string> SetKeepAwake,
    Action OpenWindow,
    Action Exit);
