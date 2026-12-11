using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;
using SysTempControl;
using Windows.Graphics;
using Windows.Storage.Pickers;

namespace AntiHeatGuard.WinUI;

/// <summary>Окно настроек с боковой навигацией и немедленным применением изменений.</summary>
public sealed partial class MainWindow : Window
{
    private readonly App _app;
    private readonly SettingsPagesViewModel _pages;
    private readonly IntPtr _hwnd;
    private TaskCompletionSource<bool>? _panelCompletion;
    private bool _loading = true;

    public MainWindow()
    {
        InitializeComponent();
        _app = (App)Application.Current;
        _pages = new SettingsPagesViewModel(_app.Settings, new SettingsActions(
            _app.ChangeLanguage, _app.SetLogging, _app.SetDisplayMode, _app.SetWidgetStyle,
            _app.SetTopMost, _app.SetWidgetShadow, _app.SetShutdownTimer, _app.SetKeepAwake, _app.SetOverheat,
            _app.SetTransparency, _app.SetAccentTint, _app.SetAccentOnly));
        GeneralPage.DataContext = _pages.General;
        WidgetPage.DataContext = _pages.Widget;
        PowerPage.DataContext = _pages.Power;
        AppearancePage.DataContext = _pages.Appearance;
        _pages.Power.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName is nameof(PowerSettingsViewModel.IsShutdownCustom)
                or nameof(PowerSettingsViewModel.IsAwakeCustom)) UpdatePowerEditors();
        };
        _hwnd = WinRT.Interop.WindowNative.GetWindowHandle(this);
        ConfigureWindow();
        ReloadSettings();
        ApplyAppearance(_app.Settings);
        VersionText.Text = $"Версия {GetType().Assembly.GetName().Version?.ToString(3) ?? "3.0.1"}";
        _loading = false;
        _ = LoadAutostartAsync();
    }

    private void ConfigureWindow()
    {
        var id = Microsoft.UI.Win32Interop.GetWindowIdFromWindow(_hwnd);
        var appWindow = AppWindow.GetFromWindowId(id);
        var area = DisplayArea.GetFromWindowId(appWindow.Id, DisplayAreaFallback.Primary);
        var work = area?.WorkArea ?? new RectInt32(0, 0, 1920, 1080);
        var width = Math.Min(1500, Math.Max(1100, work.Width - 80));
        var height = Math.Min(860, Math.Max(700, work.Height - 80));
        appWindow.Resize(new SizeInt32(width, height));
        appWindow.Move(new PointInt32(
            work.X + Math.Max(0, (work.Width - width) / 2),
            work.Y + Math.Max(0, (work.Height - height) / 2)));
    }

    private void ReloadSettings()
    {
        _loading = true;
        var settings = _app.Settings;

        _pages.Load(settings);
        LanguageCombo.Items.Clear();
        foreach (var (code, name) in Strings.Available())
            LanguageCombo.Items.Add(new ComboBoxItem { Content = name, Tag = code });
        // Список создаётся после привязки: повторяем выбор, когда элементы уже доступны.
        LanguageCombo.SelectedValue = settings.Language;

        SensorsItems.ItemsSource = _app.Sensors.Readings;
        FansItems.ItemsSource = _app.Fans.Readings;
        LoadFanModes();
        LoadGroups();

        UpdatePowerEditors();
        _loading = false;
    }

    private void LoadFanModes()
    {
        var settings = _app.Settings;
        var modeChoices = settings.Profiles
            .Select(profile => new ModeChoice(profile.Name, profile.Name)).ToList();
        FanModeCombo.ItemsSource = modeChoices;
        var selected = _app.AppliedMode ?? settings.ActiveProfile;
        FanModeCombo.SelectedItem = modeChoices.FirstOrDefault(choice => choice.Name == selected)
            ?? modeChoices.FirstOrDefault();
        ShowProfileSummary((FanModeCombo.SelectedItem as ModeChoice)?.Name);
    }

    private void ShowProfileSummary(string? name)
    {
        var profile = ProfileLibrary.Find(_app.Settings.Profiles, name);
        if (profile is null)
        {
            SelectedProfileSummary.Text = "Профиль не выбран.";
            return;
        }

        SelectedProfileSummary.Text =
            $"Базовая скорость: {profile.BaselinePercent:F0}%\n" +
            $"Температурный диапазон: {profile.EnterTemp:F0}–{profile.FullSpeedTemp:F0} °C; " +
            $"скорость усиления: {profile.MinPercent:F0}–{profile.MaxPercent:F0}%\n" +
            $"Усиление CPU: {(profile.CpuBoostEnabled ? "включено" : "выключено")}; " +
            $"GPU: {(profile.GpuBoostEnabled ? "включено" : "выключено")}\n" +
            $"Подтверждение нагрева: {profile.ArmSeconds} с; падения: {profile.DropConfirmSeconds} с\n" +
            $"Повышение: {profile.RampUpSeconds} с; удержание: {profile.ReleaseSeconds} с; " +
            $"снижение: {profile.RampDownSeconds} с\n" +
            $"Кривая плавности: {EasingFunctions.Normalize(profile.EasingCurve)}";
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
        SystemBackdrop = settings.UiTransparency ? AcrylicAppearance.CreateBackdrop(settings) : null;
        if (!settings.UiTransparency)
            RootGrid.Background = (Brush)Application.Current.Resources["ApplicationPageBackgroundThemeBrush"];
        else if (settings.UiAccentOnly)
            RootGrid.Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent);
        else
            RootGrid.Background = new SolidColorBrush(Windows.UI.Color.FromArgb(217, 31, 31, 31));

        string[] keys = ["SystemAccentColor", "SystemAccentColorLight1", "SystemAccentColorLight2",
            "SystemAccentColorLight3", "SystemAccentColorDark1", "SystemAccentColorDark2", "SystemAccentColorDark3"];
        var resources = RootGrid.Resources ??= new ResourceDictionary();
        var accent = settings.UiAccent ?? "";
        if (accent.StartsWith('#') && AcrylicAppearance.TryParseColor(accent, out var color))
            foreach (var key in keys) resources[key] = color;
        else
            foreach (var key in keys) resources.Remove(key);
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

    private void FanModeCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (FanModeCombo.SelectedItem is not ModeChoice choice) return;
        ShowProfileSummary(choice.Name);
        if (!_loading) _app.SelectFanMode(choice.Name);
    }

    private void UpdatePowerEditors()
    {
        ShutdownMinutes.Visibility = _pages.Power.IsShutdownCustom ? Visibility.Visible : Visibility.Collapsed;
        AwakeMinutes.Visibility = _pages.Power.IsAwakeCustom ? Visibility.Visible : Visibility.Collapsed;
    }

    private void EditProfiles_Click(object sender, RoutedEventArgs e)
    {
        var panel = new ProfilesPanel(_app.Settings.Profiles, CloseSidePanel);
        panel.Saved += profiles =>
        {
            _app.UpdateProfiles(profiles);
            ReloadSettings();
            CloseSidePanel();
        };
        ShowSidePanel(panel);
    }

    private void EditGroups_Click(object sender, RoutedEventArgs e)
    {
        var panel = new GroupsPanel(_app.Settings.ProfileGroups,
            _app.Settings.Profiles, CloseSidePanel);
        panel.Saved += groups =>
        {
            _app.UpdateGroups(groups);
            ReloadSettings();
            CloseSidePanel();
        };
        ShowSidePanel(panel);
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
        if (!await ConfirmAsync("Сбросить настройки?",
                "Все параметры будут возвращены к рекомендуемым значениям.",
                "Сбросить", "Отмена")) return;
        _app.ResetSettings();
        await Autostart.SetAsync(true);
        ReloadSettings();
        ApplyAppearance(_app.Settings);
        AutostartToggle.IsOn = true;
    }

    private async Task ShowMessage(string title, string message) =>
        await ConfirmAsync(title, message, null, "OK");

    private Task<bool> ConfirmAsync(string title, string message,
        string? primaryText, string closeText)
    {
        CloseSidePanel();
        var completion = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        _panelCompletion = completion;
        ShowSidePanel(SidePanel.Message(title, message, primaryText,
            () =>
            {
                _panelCompletion?.TrySetResult(true);
                CloseSidePanel();
            }, CloseSidePanel, closeText));
        return completion.Task;
    }

    private void ShowSidePanel(UIElement panel)
    {
        SidePanelContent.Content = panel;
        PanelHost.Visibility = Visibility.Visible;
        SidePanelBorder.RenderTransform = new TranslateTransform { X = 64 };
        var slide = new DoubleAnimation
        {
            From = 64,
            To = 0,
            Duration = new Duration(TimeSpan.FromMilliseconds(180)),
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
        };
        Storyboard.SetTarget(slide, SidePanelBorder);
        Storyboard.SetTargetProperty(slide, "(UIElement.RenderTransform).(TranslateTransform.X)");
        new Storyboard { Children = { slide } }.Begin();
    }

    private void CloseSidePanel()
    {
        PanelHost.Visibility = Visibility.Collapsed;
        SidePanelContent.Content = null;
        _panelCompletion?.TrySetResult(false);
        _panelCompletion = null;
    }

    private sealed record ModeChoice(string Name, string Label);
}
