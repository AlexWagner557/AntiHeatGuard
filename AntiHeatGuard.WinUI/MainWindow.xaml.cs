using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using SysTempControl;
using Windows.Graphics;
using Windows.Storage.Pickers;
using Windows.UI.ViewManagement;

namespace AntiHeatGuard.WinUI;

/// <summary>Окно настроек с боковой навигацией и немедленным применением изменений.</summary>
public sealed partial class MainWindow : Window
{
    private readonly App _app;
    private readonly IntPtr _hwnd;
    private bool _loading = true;

    public MainWindow()
    {
        InitializeComponent();
        _app = (App)Application.Current;
        _hwnd = WinRT.Interop.WindowNative.GetWindowHandle(this);
        ConfigureWindow();
        ReloadSettings();
        ApplyAppearance(_app.Settings);
        VersionText.Text = $"Версия {GetType().Assembly.GetName().Version?.ToString(3) ?? "2.2.0"}";
        _loading = false;
        _ = LoadAutostartAsync();
    }

    private void ConfigureWindow()
    {
        var id = Microsoft.UI.Win32Interop.GetWindowIdFromWindow(_hwnd);
        var appWindow = AppWindow.GetFromWindowId(id);
        const int width = 1280;
        const int height = 800;
        appWindow.Resize(new SizeInt32(width, height));
        var area = DisplayArea.GetFromWindowId(appWindow.Id, DisplayAreaFallback.Primary);
        if (area is not null)
        {
            var work = area.WorkArea;
            appWindow.Move(new PointInt32(
                work.X + Math.Max(0, (work.Width - width) / 2),
                work.Y + Math.Max(0, (work.Height - height) / 2)));
        }
    }

    private void ReloadSettings()
    {
        _loading = true;
        var settings = _app.Settings;

        LanguageCombo.Items.Clear();
        foreach (var (code, name) in Strings.Available())
            LanguageCombo.Items.Add(new ComboBoxItem { Content = name, Tag = code });
        SelectByTag(LanguageCombo, settings.Language);

        LoggingToggle.IsOn = settings.LoggingEnabled;
        SelectByTag(DisplayModeCombo, settings.Mode);
        SelectByTag(WidgetStyleCombo, settings.WidgetStyle switch
        {
            "CompactH" => "CompactHorizontal",
            "CompactV" => "CompactVertical",
            var style => style
        });
        TopMostToggle.IsOn = settings.WidgetTopMost;
        AcrylicToggle.IsOn = settings.UiTransparency;
        SelectByTag(AccentCombo, settings.UiAccent);

        SensorsItems.ItemsSource = _app.Sensors.Readings;
        FansItems.ItemsSource = _app.Fans.Readings;
        RulesItems.ItemsSource = _app.Settings.FanRules
            .Where(rule => _app.Fans.Readings.Any(fan => fan.Id == rule.FanId && fan.Controllable))
            .Select(rule =>
            {
                var fan = _app.Fans.Readings.First(fan => fan.Id == rule.FanId);
                var sensor = _app.Sensors.Readings.FirstOrDefault(reading => reading.Id == rule.SensorId);
                var label = $"{fan.DisplayName}: {sensor?.ShortName ?? rule.SensorId} > {rule.EnterTemp:F0}° → " +
                    $"{rule.MinPercent:F0}-{rule.MaxPercent:F0}% · включение {rule.ArmSeconds} с · удержание {rule.ReleaseSeconds} с";
                return new RuleItem(rule, label);
            }).ToArray();

        LoadFanModes();
        LoadGroups();

        var shutdownMinutes = settings.Power.ShutdownAt is { } shutdownAt
            ? Math.Max(1, (int)Math.Round((shutdownAt - DateTime.Now).TotalMinutes)) : 45;
        ShutdownMinutes.Value = shutdownMinutes;
        SelectByTag(ShutdownCombo, shutdownMinutes is 30 or 60 or 120 or 180
            ? shutdownMinutes.ToString() : settings.Power.ShutdownAt is null ? "0" : "Custom");

        var awakeCustom = settings.Power.KeepAwake is ['M', .. var digits]
            && int.TryParse(digits, out var parsed) ? parsed : 45;
        AwakeMinutes.Value = awakeCustom;
        var awakeTag = settings.Power.KeepAwake is "Default" or "Indefinite" or "M30" or "M60" or "M120"
            ? settings.Power.KeepAwake : "Custom";
        SelectByTag(AwakeCombo, awakeTag);

        OverheatToggle.IsOn = settings.Power.OverheatProtection;
        OverheatTemp.Value = settings.Power.OverheatTemp;
        OverheatMinutes.Value = settings.Power.OverheatSeconds / 60.0;
        UpdatePowerEditors();
        _loading = false;
    }

    private void LoadFanModes()
    {
        var settings = _app.Settings;
        var modeChoices = settings.Profiles
            .Select(profile => new ModeChoice(profile.Name, profile.Name)).ToList();
        if (_app.Fans.Readings.Any(fan => fan.Controllable))
            modeChoices.AddRange(settings.StaticPresets.Select(preset =>
                new ModeChoice(preset.Name, $"{preset.Name} (фикс.)")));
        FanModeCombo.ItemsSource = modeChoices;
        var selected = _app.AppliedMode ?? (settings.ActiveStaticPreset is { Length: > 0 } active
            ? active : settings.ActiveProfile);
        FanModeCombo.SelectedItem = modeChoices.FirstOrDefault(choice => choice.Name == selected)
            ?? modeChoices.FirstOrDefault();
    }

    private void LoadGroups()
    {
        var labels = _app.Settings.ProfileGroups
            .Select(group => $"{group.Name} → {group.ProfileName}").ToArray();
        GroupsItems.ItemsSource = labels;
        GroupsEmptyText.Visibility = labels.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    internal void RefreshFanModes()
    {
        _loading = true;
        LoadFanModes();
        _loading = false;
    }

    private void NavigationView_ItemInvoked(NavigationView sender, NavigationViewItemInvokedEventArgs args)
    {
        if (args.InvokedItemContainer is not NavigationViewItem item) return;
        var tag = item.Tag as string;
        GeneralPage.Visibility = tag == "General" ? Visibility.Visible : Visibility.Collapsed;
        WidgetPage.Visibility = tag == "Widget" ? Visibility.Visible : Visibility.Collapsed;
        SensorsPage.Visibility = tag == "Sensors" ? Visibility.Visible : Visibility.Collapsed;
        FansPage.Visibility = tag == "Fans" ? Visibility.Visible : Visibility.Collapsed;
        ProfilesPage.Visibility = tag == "Profiles" ? Visibility.Visible : Visibility.Collapsed;
        PowerPage.Visibility = tag == "Power" ? Visibility.Visible : Visibility.Collapsed;
        AppearancePage.Visibility = tag == "Appearance" ? Visibility.Visible : Visibility.Collapsed;
        AboutPage.Visibility = tag == "About" ? Visibility.Visible : Visibility.Collapsed;
        ContentScroll.ChangeView(null, 0, null, true);
    }

    internal void ApplyAppearance(AppSettings settings)
    {
        SystemBackdrop = settings.UiTransparency ? new DesktopAcrylicBackdrop() : null;
        if (!settings.UiTransparency)
            RootGrid.Background = (Brush)Application.Current.Resources["ApplicationPageBackgroundThemeBrush"];
        else
            RootGrid.Background = new SolidColorBrush(Windows.UI.Color.FromArgb(217, 31, 31, 31));

        string[] keys = ["SystemAccentColor", "SystemAccentColorLight1", "SystemAccentColorLight2",
            "SystemAccentColorLight3", "SystemAccentColorDark1", "SystemAccentColorDark2", "SystemAccentColorDark3"];
        if (settings.UiAccent.StartsWith('#') && TryParseColor(settings.UiAccent, out var color))
            foreach (var key in keys) RootGrid.Resources[key] = color;
        else
            foreach (var key in keys) RootGrid.Resources.Remove(key);
    }

    private void LanguageCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_loading && SelectedTag(LanguageCombo) is { } code) _app.ChangeLanguage(code);
    }

    private async Task LoadAutostartAsync()
    {
        try
        {
            var enabled = await Autostart.IsEnabledAsync();
            AutostartToggle.IsOn = enabled;
            AutostartToggle.IsEnabled = true;
        }
        catch
        {
            AutostartToggle.IsEnabled = true;
        }
    }

    private async void AutostartToggle_Toggled(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        var desired = AutostartToggle.IsOn;
        AutostartToggle.IsEnabled = false;
        var error = await Autostart.SetAsync(desired);
        AutostartToggle.IsEnabled = true;
        if (error is null) return;
        _loading = true;
        AutostartToggle.IsOn = !desired;
        _loading = false;
        await ShowMessage("Автозапуск", error);
    }

    private void LoggingToggle_Toggled(object sender, RoutedEventArgs e)
    {
        if (!_loading) _app.SetLogging(LoggingToggle.IsOn);
    }

    private void DisplayModeCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_loading && SelectedTag(DisplayModeCombo) is { } mode) _app.SetDisplayMode(mode);
    }

    private void WidgetStyleCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_loading && SelectedTag(WidgetStyleCombo) is { } style) _app.SetWidgetStyle(style);
    }

    private void TopMostToggle_Toggled(object sender, RoutedEventArgs e)
    {
        if (!_loading) _app.SetTopMost(TopMostToggle.IsOn);
    }

    private void Sensor_Toggled(object sender, RoutedEventArgs e)
    {
        if (!_loading && sender is FrameworkElement { DataContext: SensorReading reading })
            _app.SelectSensor(reading, ((ToggleSwitch)sender).IsOn);
    }

    private void Fan_Toggled(object sender, RoutedEventArgs e)
    {
        if (!_loading && sender is FrameworkElement { DataContext: FanReading fan })
            _app.SelectFan(fan, ((ToggleSwitch)sender).IsOn);
    }

    private void Rule_Toggled(object sender, RoutedEventArgs e)
    {
        if (!_loading && sender is FrameworkElement { DataContext: RuleItem item })
            _app.SetRuleBoost(item.Rule, ((ToggleSwitch)sender).IsOn);
    }

    private void FanModeCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_loading && FanModeCombo.SelectedItem is ModeChoice choice) _app.SelectFanMode(choice.Name);
    }

    private void ShutdownCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        UpdatePowerEditors();
        if (_loading || SelectedTag(ShutdownCombo) is not { } tag) return;
        if (tag == "Custom") _app.SetShutdownTimer((int)ShutdownMinutes.Value);
        else if (int.TryParse(tag, out var minutes)) _app.SetShutdownTimer(minutes);
    }

    private void ShutdownMinutes_ValueChanged(NumberBox sender, NumberBoxValueChangedEventArgs args)
    {
        if (!_loading && SelectedTag(ShutdownCombo) == "Custom" && !double.IsNaN(sender.Value))
            _app.SetShutdownTimer((int)sender.Value);
    }

    private void AwakeCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        UpdatePowerEditors();
        if (_loading || SelectedTag(AwakeCombo) is not { } tag) return;
        if (tag == "Custom" && !double.IsNaN(AwakeMinutes.Value))
            _app.SetKeepAwake($"M{(int)AwakeMinutes.Value}");
        else if (tag != "Custom") _app.SetKeepAwake(tag);
    }

    private void AwakeMinutes_ValueChanged(NumberBox sender, NumberBoxValueChangedEventArgs args)
    {
        if (!_loading && SelectedTag(AwakeCombo) == "Custom" && !double.IsNaN(sender.Value))
            _app.SetKeepAwake($"M{(int)sender.Value}");
    }

    private void UpdatePowerEditors()
    {
        ShutdownMinutes.Visibility = SelectedTag(ShutdownCombo) == "Custom" ? Visibility.Visible : Visibility.Collapsed;
        AwakeMinutes.Visibility = SelectedTag(AwakeCombo) == "Custom" ? Visibility.Visible : Visibility.Collapsed;
    }

    private void Overheat_Changed(object sender, RoutedEventArgs e) => ApplyOverheat();

    private void Overheat_Changed(NumberBox sender, NumberBoxValueChangedEventArgs args) => ApplyOverheat();

    private void ApplyOverheat()
    {
        if (_loading || double.IsNaN(OverheatTemp.Value) || double.IsNaN(OverheatMinutes.Value)) return;
        _app.SetOverheat(OverheatToggle.IsOn, (float)OverheatTemp.Value, (int)OverheatMinutes.Value * 60);
    }

    private void AcrylicToggle_Toggled(object sender, RoutedEventArgs e)
    {
        if (!_loading) _app.SetTransparency(AcrylicToggle.IsOn);
    }

    private void AccentCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_loading && SelectedTag(AccentCombo) is { } accent) _app.SetAccentTint(accent);
    }

    private async void EditProfiles_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new ProfilesDialog(_app.Settings.Profiles) { XamlRoot = Content.XamlRoot };
        if (await dialog.ShowAsync() != ContentDialogResult.Primary || dialog.Result is not { } profiles) return;
        _app.UpdateProfiles(profiles);
        ReloadSettings();
    }

    private async void EditStaticSpeeds_Click(object sender, RoutedEventArgs e)
    {
        var fans = _app.Fans.Readings.Where(fan => fan.Controllable).ToArray();
        if (fans.Length == 0)
        {
            await ShowMessage("Фиксированные скорости", "Управляемые вентиляторы не обнаружены.");
            return;
        }
        var dialog = new StaticSpeedsDialog(_app.Settings.StaticPresets, fans) { XamlRoot = Content.XamlRoot };
        if (await dialog.ShowAsync() != ContentDialogResult.Primary || dialog.Result is not { } presets) return;
        _app.UpdateStaticPresets(presets);
        ReloadSettings();
    }

    private async void EditGroups_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new GroupsDialog(_app.Settings.ProfileGroups, _app.Settings.Profiles,
            _app.Settings.StaticPresets) { XamlRoot = Content.XamlRoot };
        if (await dialog.ShowAsync() != ContentDialogResult.Primary || dialog.Result is not { } groups) return;
        _app.UpdateGroups(groups);
        ReloadSettings();
    }

    private async void Export_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var picker = new FileSavePicker
            {
                SuggestedStartLocation = PickerLocationId.DocumentsLibrary,
                SuggestedFileName = "anti-heat-guard-settings"
            };
            picker.FileTypeChoices.Add("JSON", [".json"]);
            WinRT.Interop.InitializeWithWindow.Initialize(picker, _hwnd);
            var file = await picker.PickSaveFileAsync();
            if (file is not null) await _app.ExportSettings(file.Path);
        }
        catch (Exception error)
        {
            await ShowMessage("Экспорт", error.Message);
        }
    }

    private async void Import_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var picker = new FileOpenPicker { SuggestedStartLocation = PickerLocationId.DocumentsLibrary };
            picker.FileTypeFilter.Add(".json");
            WinRT.Interop.InitializeWithWindow.Initialize(picker, _hwnd);
            var file = await picker.PickSingleFileAsync();
            if (file is null) return;
            await _app.ImportSettings(file.Path);
            ReloadSettings();
            ApplyAppearance(_app.Settings);
        }
        catch (Exception error)
        {
            await ShowMessage("Импорт", error.Message);
        }
    }

    private async void Reset_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new ContentDialog
        {
            XamlRoot = Content.XamlRoot,
            Title = "Сбросить настройки?",
            Content = "Все параметры будут возвращены к рекомендуемым значениям.",
            PrimaryButtonText = "Сбросить",
            CloseButtonText = "Отмена",
            DefaultButton = ContentDialogButton.Close
        };
        if (await dialog.ShowAsync() != ContentDialogResult.Primary) return;
        _app.ResetSettings();
        await Autostart.SetAsync(true);
        ReloadSettings();
        ApplyAppearance(_app.Settings);
        AutostartToggle.IsOn = true;
    }

    private async Task ShowMessage(string title, string message)
    {
        var dialog = new ContentDialog
        {
            XamlRoot = Content.XamlRoot,
            Title = title,
            Content = message,
            CloseButtonText = "OK"
        };
        await dialog.ShowAsync();
    }

    private static string? SelectedTag(ComboBox combo) =>
        (combo.SelectedItem as ComboBoxItem)?.Tag as string;

    private static void SelectByTag(ComboBox combo, string? tag)
    {
        combo.SelectedItem = combo.Items.OfType<ComboBoxItem>()
            .FirstOrDefault(item => Equals(item.Tag as string, tag)) ?? combo.Items.OfType<ComboBoxItem>().FirstOrDefault();
    }

    private static bool TryParseColor(string hex, out Windows.UI.Color color)
    {
        color = default;
        if (hex.Length != 7 || !int.TryParse(hex[1..], System.Globalization.NumberStyles.HexNumber,
                System.Globalization.CultureInfo.InvariantCulture, out var rgb)) return false;
        color = Windows.UI.Color.FromArgb(255, (byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);
        return true;
    }

    private sealed record ModeChoice(string Name, string Label);
    private sealed record RuleItem(FanRule Rule, string Label);
}
