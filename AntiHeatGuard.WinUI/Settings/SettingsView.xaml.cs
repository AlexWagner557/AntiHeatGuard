using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;
using SysTempControl;

namespace AntiHeatGuard.WinUI;

/// <summary>Навигация и загрузка разделов настроек при первом открытии.</summary>
public sealed partial class SettingsView : UserControl
{
    private static readonly Version CurrentVersion = typeof(SettingsView).Assembly.GetName().Version!;
    private readonly App _app;
    private readonly SettingsPagesViewModel _pages;
    private IntPtr WindowHandle => Microsoft.UI.Win32Interop.GetWindowFromWindowId(XamlRoot.ContentIslandEnvironment.AppWindowId);
    private TaskCompletionSource<bool>? _panelCompletion;
    private readonly HashSet<string> _initializedPages = ["General"];
    private FrameworkElement _currentPage;
    private bool _loading = true;
    private bool _closed;

    public SettingsView()
    {
        InitializeComponent();
        _app = (App)Application.Current;
        _pages = new SettingsPagesViewModel(_app.Settings, new SettingsActions(
            _app.ChangeLanguage, _app.SetLogging, _app.SetDisplayMode, _app.SetWidgetStyle,
            _app.SetTopMost, _app.SetWidgetShadow, _app.SetShutdownTimer, _app.SetKeepAwake, _app.SetOverheat,
            _app.SetTransparency, _app.SetAccentTint, _app.SetAccentOnly, _app.SetResources));
        GeneralPage.DataContext = _pages.General;
        _currentPage = GeneralPage;
        RootGrid.Loaded += OnSettingsLoaded;
        _loading = false;
    }

    internal void OnWindowClosed()
    {
        _closed = true;
        DetachLiveItems();
        _app.ResourceWidget.SetSettingsVisible(false);
        CloseSidePanel();
    }

    private void OnSettingsLoaded(object sender, RoutedEventArgs args)
    {
        RootGrid.Loaded -= OnSettingsLoaded;
        ShowIssues();
        _ = LoadLanguagesAsync();
        _ = LoadAutostartAsync();
    }

    private async Task LoadLanguagesAsync()
    {
        var languages = await Task.Run(() => Strings.Available());
        if (_closed) return;
        foreach (var (code, name) in languages)
            LanguageCombo.Items.Add(new ComboBoxItem { Content = name, Tag = code });
        SelectLanguage();
    }

    private void SelectLanguage()
    {
        LanguageCombo.SelectedItem = LanguageCombo.Items.Cast<ComboBoxItem>()
            .FirstOrDefault(item => Equals(item.Tag, _app.Settings.Language));
    }

    internal void ShowIssues()
    {
        if (_closed) return;
        RecoveryNotice.IsOpen = _app.ReadError is not null;
        RecoveryNotice.Message = Loc.T("settings.recovery", _app.ReadError ?? "");
        HardwareNotice.IsOpen = _app.HardwareError is not null;
        HardwareNotice.Message = Loc.T("hardware.failed", _app.HardwareError ?? "");
    }

    private async void RetryHardware_Click(object sender, RoutedEventArgs e)
    {
        RetryHardware.IsEnabled = false;
        try { await _app.RetryHardwareAsync(); }
        finally
        {
            if (!_closed)
            {
                RetryHardware.IsEnabled = true;
                ShowIssues();
            }
        }
    }

    internal void ReloadHardware()
    {
        if (_currentPage == TemperaturePage) LoadTemperatureItems();
        if (HardwarePage is not null) LoadHardware();
        RefreshFanModes();
        if (ProfilesPage is not null) LoadGroups();
        ReloadPower();
    }

    internal void ReloadPower() => _pages.Power.Load(_app.Settings);

    internal void ReloadWidgetSettings() => _pages.Widget.Load(_app.Settings);

    private void ReloadSettings()
    {
        _loading = true;
        _pages.Load(_app.Settings);
        if (_currentPage == TemperaturePage) LoadTemperatureItems();
        if (_currentPage == ResourcesPage) LoadResourceItems();
        SelectLanguage();
        if (FansPage is not null) LoadFanModes();
        if (ProfilesPage is not null) LoadGroups();
        if (SchedulesPage is not null) LoadSchedules();
        if (PowerPage is not null) UpdatePowerEditors();
        _loading = false;
    }

    private void LanguageCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || LanguageCombo.SelectedItem is not ComboBoxItem { Tag: string code }) return;
        if (!string.Equals(code, _app.Settings.Language, StringComparison.Ordinal)) _app.ChangeLanguage(code);
    }

    internal void OnLanguageChanged()
    {
        CloseSidePanel();
        ShowIssues();
        if (AboutPage is not null) UpdateVersion();
        ReloadSettings();
        if (SchedulesPage is not null) ScheduleStatus.Text = "";
        if (HardwarePage is not null) LoadHardware();
    }

    private void UpdateVersion() =>
        VersionText.Text = Loc.T("about.version", System.Diagnostics.FileVersionInfo.GetVersionInfo(GetType().Assembly.Location).ProductVersion?.Split('+')[0] ?? CurrentVersion.ToString(3));

    private void LoadHardware() =>
        HardwarePage.DataContext = new HardwareViewModel(
            _app.Hardware.Sensors?.Devices ?? [], _app.Hardware.Readings, _app.Hardware.FanReadings, Loc.Current);

    private void LoadFanModes()
    {
        var settings = _app.Settings;
        FanModeCombo.IsEnabled = EditProfilesButton.IsEnabled = _app.Hardware.Cooling is not null;
        var modeChoices = settings.Profiles
            .Select(profile => new ModeChoice(profile.Name, Loc.ModeName(profile.Name))).ToList();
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
            SelectedProfileSummary.Text = Loc.T("profile.none");
            return;
        }

        SelectedProfileSummary.Text =
            Loc.T("profile.summaryBaseline", profile.BaselinePercent) +
            Loc.T("profile.summaryRange", profile.EnterTemp, profile.FullSpeedTemp,
                profile.MinPercent, profile.MaxPercent) +
            Loc.T("profile.summaryBoost",
                Loc.T(profile.CpuBoostEnabled ? "common.enabled" : "common.disabled"),
                Loc.T(profile.GpuBoostEnabled ? "common.enabled" : "common.disabled")) +
            Loc.T("profile.summaryConfirm", profile.ArmSeconds, profile.DropConfirmSeconds) +
            Loc.T("profile.summaryRamp", profile.RampUpSeconds, profile.ReleaseSeconds, profile.RampDownSeconds) +
            Loc.T("profile.summaryEasing", EasingFunctions.Normalize(profile.EasingCurve));
    }

    private void LoadGroups()
    {
        EditGroupsButton.IsEnabled = _app.Hardware.Cooling is not null;
        var labels = _app.Settings.ProfileGroups
            .Select(group => $"{group.Name} → {Loc.ModeName(group.ProfileName)}").ToArray();
        GroupsItems.ItemsSource = labels;
        GroupsEmptyText.Visibility = labels.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    internal void RefreshFanModes()
    {
        if (FansPage is null) return;
        _loading = true;
        LoadFanModes();
        _loading = false;
    }

    private void NavigationView_ItemInvoked(NavigationView sender, NavigationViewItemInvokedEventArgs args)
    {
        if (args.InvokedItemContainer is not NavigationViewItem item) return;
        if (item.Tag is string tag) ShowPage(tag);
    }

    private void ShowPage(string tag)
    {
        // x:Load откладывает создание раздела до первого обращения по имени.
        if (FindName(tag + "Page") is not FrameworkElement page || page == _currentPage) return;
        DetachLiveItems();
        _currentPage.Visibility = Visibility.Collapsed;
        _currentPage = page;
        if (_initializedPages.Add(tag)) InitializePage(tag);
        _app.ResourceWidget.SetSettingsVisible(tag == "Resources");
        if (tag == "Temperature") LoadTemperatureItems();
        if (tag == "Resources")
        {
            _app.ResourceWidget.RowsChanged += LoadResourceItems;
            LoadResourceItems();
        }
        page.Visibility = Visibility.Visible;
        ContentScroll.ChangeView(null, 0, null, true);
    }

    private void InitializePage(string tag)
    {
        switch (tag)
        {
            case "Temperature":
                TemperaturePage.DataContext = _pages.Widget;
                break;
            case "Resources":
                ResourcesPage.DataContext = _pages.Widget;
                break;
            case "Fans":
                RefreshFanModes();
                break;
            case "Hardware":
                LoadHardware();
                break;
            case "Profiles":
                LoadGroups();
                break;
            case "Power":
                PowerPage.DataContext = _pages.Power;
                _pages.Power.PropertyChanged += (_, args) =>
                {
                    if (args.PropertyName is nameof(PowerSettingsViewModel.IsShutdownCustom)
                        or nameof(PowerSettingsViewModel.IsAwakeCustom)) UpdatePowerEditors();
                };
                UpdatePowerEditors();
                break;
            case "Schedules":
                LoadSchedules();
                break;
            case "Appearance":
                SharedWidgetOptions.DataContext = _pages.Widget;
                AppearancePage.DataContext = _pages.Appearance;
                break;
            case "About":
                UpdateVersion();
                break;
        }
    }

    internal void ApplyAppearance(AppSettings settings)
    {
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

    private async Task<string?> LoadAutostartAsync()
    {
        AutostartToggle.IsEnabled = false;
        try
        {
            await _app.Configuration.WaitForIdleAsync();
            if (_closed) return null;
            var enabled = await Autostart.IsEnabledAsync();
            if (!_closed)
            {
                ShowAutostartState(enabled);
                AutostartToggle.IsEnabled = true;
                ToolTipService.SetToolTip(AutostartToggle, null);
            }
            return null;
        }
        catch (Exception error)
        {
            if (!_closed) ToolTipService.SetToolTip(AutostartToggle, error.Message);
            return error.Message;
        }
    }

    private void ShowAutostartState(bool enabled)
    {
        AutostartToggle.Toggled -= AutostartToggle_Toggled;
        try { AutostartToggle.IsOn = enabled; }
        finally { AutostartToggle.Toggled += AutostartToggle_Toggled; }
    }

    private async void AutostartToggle_Toggled(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        var desired = AutostartToggle.IsOn;
        AutostartToggle.IsEnabled = false;
        var error = await _app.Configuration.SetAutostartAsync(desired);
        if (_closed) return;
        var check = await LoadAutostartAsync();
        if (_closed) return;
        error ??= check;
        if (AutostartToggle.IsOn != desired) error ??= Loc.T("settings.autostartFailed");
        if (error is not null) await ShowMessage(Loc.T("menu.autostart"), error);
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

    private void LoadSchedules()
    {
        var wasLoading = _loading;
        _loading = true;
        var schedules = _app.Settings.Schedules;
        DailyShutdownToggle.IsOn = schedules.DailyShutdownEnabled;
        DailyShutdownTime.Time = ScheduleTime.TryParse(schedules.DailyShutdownTime, out var time)
            ? time : new TimeSpan(4, 0, 0);
        var labels = schedules.Programs.Select(program =>
            $"{(program.Enabled ? "●" : "○")} {program.Name} — {Loc.T("schedules.dailyAt", program.Time)}; {program.Path}").ToArray();
        ScheduledProgramsItems.ItemsSource = labels;
        SchedulesEmptyText.Visibility = labels.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        _loading = wasLoading;
    }

    private async void DailyShutdownToggle_Toggled(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        _app.Settings.Schedules.DailyShutdownEnabled = DailyShutdownToggle.IsOn;
        await ApplyScheduleChangesAsync();
    }

    private async void DailyShutdownTime_Changed(object sender, object e)
    {
        if (_loading) return;
        _app.Settings.Schedules.DailyShutdownTime = DailyShutdownTime.Time.ToString(@"hh\:mm");
        await ApplyScheduleChangesAsync();
    }

    private void EditSchedules_Click(object sender, RoutedEventArgs e)
    {
        var panel = new SchedulesPanel(_app.Settings.Schedules.Programs, WindowHandle, CloseSidePanel);
        panel.Saved += async programs =>
        {
            CloseSidePanel();
            await ApplyScheduleChangesAsync(programs);
        };
        ShowSidePanel(panel);
    }

    private void EnableScheduleEditors(bool enabled)
    {
        DailyShutdownToggle.IsEnabled = DailyShutdownTime.IsEnabled = enabled;
        EditSchedulesButton.IsEnabled = ClearSchedulesButton.IsEnabled = enabled;
    }

    private async Task ApplyScheduleChangesAsync(IReadOnlyList<ScheduledProgram>? programs = null)
    {
        EnableScheduleEditors(false);
        ScheduleStatus.Text = Loc.T("schedules.applying");
        try
        {
            var error = programs is null
                ? await _app.ApplySchedulesAsync() : await _app.UpdateSchedulesAsync(programs);
            if (_closed) return;
            if (programs is not null) LoadSchedules();
            ScheduleStatus.Text = error ?? Loc.T("schedules.synced");
            if (error is not null && _currentPage == SchedulesPage)
                await ShowMessage(Loc.T("ui.scheduler"), error);
        }
        finally
        {
            if (!_closed) EnableScheduleEditors(true);
        }
    }

    private async void ClearSchedules_Click(object sender, RoutedEventArgs e)
    {
        if (!await ConfirmAsync(Loc.T("schedules.clearConfirmTitle"), Loc.T("schedules.clearConfirm"),
                Loc.T("schedules.deleteTasks"), Loc.T("common.cancel"))) return;
        ScheduleStatus.Text = Loc.T("schedules.deleting");
        SettingsNavigation.IsEnabled = false;
        try
        {
            var error = await _app.ClearScheduledTasksAsync();
            if (_closed) return;
            ReloadSettings();
            var check = await LoadAutostartAsync();
            if (_closed) return;
            error ??= check;
            if (AutostartToggle.IsOn) error ??= Loc.T("schedules.startupRemains");
            ScheduleStatus.Text = error ?? Loc.T("schedules.cleared");
            if (error is not null) await ShowMessage(Loc.T("schedules.clearTitle"), error);
        }
        finally
        {
            if (!_closed) SettingsNavigation.IsEnabled = true;
        }
    }

    private async void Export_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var path = NativeFileDialog.SaveJson(WindowHandle, "anti-heat-guard-settings.json");
            if (path is null) return;
            await _app.ExportSettings(path);
            await ShowMessage(Loc.T("ui.export"), Loc.T("export.success"));
        }
        catch (Exception error)
        {
            await ShowMessage(Loc.T("ui.export"), error.Message);
        }
    }

    private async void Import_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var path = NativeFileDialog.OpenJson(WindowHandle);
            if (path is not null) await ReplaceSettingsAsync(path);
        }
        catch (Exception error)
        {
            if (!_closed) await ShowMessage(Loc.T("ui.import"), error.Message);
        }
    }

    private async void Reset_Click(object sender, RoutedEventArgs e)
    {
        if (await ConfirmAsync(Loc.T("reset.title"), Loc.T("reset.message"),
                Loc.T("ui.reset"), Loc.T("common.cancel")))
            await ReplaceSettingsAsync(null);
    }

    private async Task ReplaceSettingsAsync(string? path)
    {
        SettingsNavigation.IsEnabled = false;
        try
        {
            var error = path is null ? await _app.ResetSettings() : await _app.ImportSettings(path);
            if (_closed) return;
            var startupError = await LoadAutostartAsync();
            if (_closed) return;
            error ??= startupError;
            if (error is not null)
                await ShowMessage(Loc.T(path is null ? "ui.reset" : "ui.import"), Loc.T("settings.partial", error));
            else if (path is not null)
                await ShowMessage(Loc.T("ui.import"), Loc.T("import.success"));
        }
        finally
        {
            if (!_closed) SettingsNavigation.IsEnabled = true;
        }
    }

    private async void CheckUpdates_Click(object sender, RoutedEventArgs e)
    {
        CheckUpdatesButton.IsEnabled = false;
        UpdateLink.Visibility = Visibility.Collapsed;
        UpdateStatus.Text = Loc.T("updates.checking");
        try
        {
            var release = await _app.CheckForUpdatesAsync();
            if (_closed) return;
            UpdateStatus.Text = UpdateService.IsNewer(release.Version, CurrentVersion)
                ? Loc.T("updates.available", release.Version.ToString(3))
                : Loc.T("updates.none", release.Tag);
            UpdateLink.NavigateUri = new Uri(release.Url);
            UpdateLink.Visibility = Visibility.Visible;
        }
        catch (Exception error)
        {
            if (!_closed) UpdateStatus.Text = Loc.T("updates.failed", error.Message);
        }
        finally
        {
            if (!_closed) CheckUpdatesButton.IsEnabled = true;
        }
    }

    private async Task ShowMessage(string title, string message) =>
        await ConfirmAsync(title, message, null, "OK");

    private Task<bool> ConfirmAsync(string title, string message,
        string? primaryText, string closeText)
    {
        if (_closed) return Task.FromResult(false);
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
