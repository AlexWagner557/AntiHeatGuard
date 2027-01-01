using System.Diagnostics;

namespace SysTempControl;

/// <summary>Координирует Windows Forms, сервис датчиков и пользовательские команды.</summary>
public sealed class TrayAppContext : ApplicationContext
{
    private readonly SettingsStore _store = SettingsStore.Default;
    private readonly DiagnosticLog _log = new(Path.Combine(AppContext.BaseDirectory, "AntiHeatGuard.log"));
    private readonly TrayIconController _tray = new();
    private readonly CancellationTokenSource _stopping = new();
    private readonly string? _forceMode;
    private readonly bool _selfTest;
    private Strings _strings = Strings.Load(Strings.DefaultCode);
    private readonly ToolStripMenuItem _startupStatus;

    private AppSettings _settings = new();
    private HardwareSession? _hardware;
    private ICoolingModeCoordinator? Cooling => _hardware?.Cooling;
    private SettingsCoordinator? _configuration;
    private ReadingUpdateCoordinator? _updates;
    private SettingsForm? _settingsForm;
    private GroupProfileMonitor? _monitor;
    private int _profileQueued;
    private WidgetPresenter? _widget;
    private ContextMenuStrip _menu;
    private IReadOnlyList<IDisplayRow> _visible = Array.Empty<IDisplayRow>();
    private IReadOnlyList<SensorReading> Readings => _hardware?.Readings ?? Array.Empty<SensorReading>();
    private IReadOnlyList<FanReading> FanReadings => _hardware?.FanReadings ?? Array.Empty<FanReading>();
    private Task _initialization = Task.CompletedTask;
    private Task? _shutdown;
    private DisplayMode _mode;
    private SynchronizationContext? _uiContext;
    private volatile bool _exitRequested;
    private bool _disposed;

    public TrayAppContext(string? forceMode = null, bool selfTest = false)
    {
        _forceMode = forceMode;
        _selfTest = selfTest;
        _startupStatus = new ToolStripMenuItem(_strings.T("menu.startupLoading")) { Enabled = false };
        _menu = BuildStartupMenu();
        try
        {
            _tray.SetMenu(_menu);
            _tray.Sync(DisplayMode.Tray, Readings);
            Application.Idle += InitializeOnIdle;
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    private ContextMenuStrip BuildStartupMenu()
    {
        var menu = new ContextMenuStrip();
        menu.Items.Add(_startupStatus);
        menu.Items.Add(_strings.T("menu.exit"), null, (_, _) => ExitThread());
        return menu;
    }

    private void InitializeOnIdle(object? sender, EventArgs args)
    {
        Application.Idle -= InitializeOnIdle;
        if (_exitRequested) return;
        if (SynchronizationContext.Current is not WindowsFormsSynchronizationContext ui)
        {
            ui = new WindowsFormsSynchronizationContext();
            SynchronizationContext.SetSynchronizationContext(ui);
        }
        _uiContext = ui;
        _initialization = InitializeAsync();
    }

    private async Task InitializeAsync()
    {
        try
        {
            (_settings, _strings) = await SettingsCoordinator.LoadAsync(_store, _log, _selfTest);
            if (_exitRequested) return;

            UiTheme.Configure(_settings.UiTransparency, _settings.UiAccent);
            _mode = TrayPresentation.ParseMode(_forceMode ?? _settings.Mode);
            _configuration = new SettingsCoordinator(_settings, _store, _log.Write);
            _hardware = new HardwareSession(_settings, _store, _log);
            _hardware.Power.Expired += OnPowerExpired;
            _hardware.Power.Failed += OnPowerFailed;
            await _hardware.OpenAsync(_strings.T("fan.name"), _stopping.Token);
            if (_exitRequested) return;
            UpdateVisible();
            _widget = new WidgetPresenter(_settings, () => _visible, SaveSettings);
            ApplyMode();
            Refresh();
            RebuildMenu();
            _updates = new ReadingUpdateCoordinator(_hardware.Sensors, _hardware.Fans,
                action => _uiContext!.Post(_ => action(), null));
            _updates.ReadingsApplied += () => Refresh(changed: true);
            _updates.Start();
            _updates.Schedule();
            _monitor = new GroupProfileMonitor(_log.Write);
            _monitor.MatchChanged += OnGroupMatchChanged;
            _monitor.Configure(_settings.ProfileGroups);
            _monitor.StartPolling(5000);
            if (_store.ReadError is { } problem)
                Warn(_strings.T("settings.recovery", problem));
            else if (!_selfTest && await _configuration.SynchronizeStartupAsync() is { } error && !_exitRequested)
                Warn(_strings.T("settings.partial", error));
            if (!_exitRequested && _hardware.Error is { } issue)
                Warn(_strings.T("hardware.failed", issue));
        }
        catch (Exception error)
        {
            if (!_startupStatus.IsDisposed)
                _startupStatus.Text = _strings.T("menu.startupError");
            Report("Ошибка запуска", error);
        }
    }

    private static void Warn(string message) =>
        MessageBox.Show(message, "Anti Heat Guard", MessageBoxButtons.OK, MessageBoxIcon.Warning);

    private void RebuildMenu()
    {
        var builder = new TrayMenu(_strings);
        var previous = _menu;
        _menu = builder.Build(Readings, FanReadings, _settings,
            Cooling?.AppliedMode ?? ManualModeName(), BuildCommands());
        _tray.SetMenu(_menu);
        previous.Dispose();
    }

    private TrayMenuCommands BuildCommands() => new(SelectSensor, SelectFan, SelectFanMode,
        EditProfiles, EditGroups,
        SetShutdownTimer, SetKeepAwake, SetOverheat, SetOverheatTemp, SetOverheatSeconds,
        SetShutdownTimerCustom, SetKeepAwakeCustom, SetOverheatTempCustom, SetOverheatSecondsCustom,
        SelectMode, SelectStyle, SetTopMost, SetLogging, SelectLanguage, ShowSettings, ShowAbout,
        ExportSettings, ImportSettings, ResetSettings, SetTransparency, SetAccentTint, ExitThread);

    private void SetTransparency(bool enabled)
    {
        _settings.UiTransparency = enabled;
        UiTheme.Configure(_settings.UiTransparency, _settings.UiAccent);
        SaveSettings();
        RebuildMenu();
    }

    private void SetAccentTint(string hex)
    {
        _settings.UiAccent = hex;
        UiTheme.Configure(_settings.UiTransparency, _settings.UiAccent);
        SaveSettings();
        RebuildMenu();
    }

    /// <summary>Окно настроек с вкладками; изменения применяются по OK.</summary>
    private void ShowSettings()
    {
        using var form = new SettingsForm(_strings, _settings, Readings, FanReadings, _mode,
            Cooling?.AppliedMode ?? ManualModeName(), BuildCommands(), _log.Write, _configuration);
        _settingsForm = form;
        try { form.ShowDialog(); }
        finally { _settingsForm = null; }
    }

    private void SelectSensor(SensorReading reading, bool enabled)
    {
        reading.Enabled = enabled;
        _settings.CaptureFrom(Readings);
        SaveSettings();
        UpdateVisible();
        _tray.Sync(_mode, AllRows());
        Refresh();
    }

    private void SelectFan(FanReading fan, bool enabled)
    {
        fan.Enabled = enabled;
        _settings.CaptureFromFans(FanReadings);
        SaveSettings();
        UpdateVisible();
        _tray.Sync(_mode, AllRows());
        Refresh();
    }

    private void SelectFanMode(string name)
    {
        Cooling?.SelectFanMode(name, _monitor?.CurrentMatch);
        RebuildMenu();
    }

    private void EditProfiles()
    {
        using var form = new ProfilesForm(_settings.Profiles, _strings);
        if (form.ShowDialog() != DialogResult.OK) return;

        Cooling?.UpdateProfiles(_settings.Profiles.Select(ProfilesEditorState.Clone).ToArray(),
            _monitor?.CurrentMatch);
        RebuildMenu();
    }

    private void EditGroups()
    {
        using var form = new GroupsForm(_settings.ProfileGroups, _settings.Profiles, _strings);
        if (form.ShowDialog() != DialogResult.OK) return;

        Cooling?.UpdateGroups(_settings.ProfileGroups.Select(GroupsEditorState.Clone).ToArray());
        SaveSettings();
        // Монитор сам пересчитает совпадение и включит нужный режим.
        _monitor?.Configure(_settings.ProfileGroups);
    }

    private string ManualModeName() => Cooling?.ManualModeName() ?? _settings.ActiveProfile;

    /// <summary>
    /// Применяет режим, выбранный группами программ либо вручную.
    /// force нужен, когда числа профиля или скорости поменяли без смены имени.
    /// </summary>
    private void ApplyDesiredMode(bool force = false)
    {
        Cooling?.ApplyDesiredMode(_monitor?.CurrentMatch, force);
        RebuildMenu();
    }

    private void OnGroupMatchChanged()
    {
        var ui = _uiContext;
        if (ui is null || _exitRequested || Interlocked.Exchange(ref _profileQueued, 1) != 0) return;
        ui.Post(_ =>
        {
            Interlocked.Exchange(ref _profileQueued, 0);
            if (!_exitRequested)
                ApplyDesiredMode();
        }, null);
    }

    private void SelectMode(DisplayMode mode)
    {
        _mode = mode;
        _settings.Mode = mode.ToString();
        SaveSettings();
        ApplyMode();
        Refresh();
    }

    private void SelectStyle(string style)
    {
        _settings.WidgetStyle = style;
        SaveSettings();
        _widget?.SetStyle();
    }

    private void SetTopMost(bool enabled)
    {
        _settings.WidgetTopMost = enabled;
        SaveSettings();
        _widget?.SetTopMost();
    }

    private void SetLogging(bool enabled)
    {
        _settings.LoggingEnabled = enabled;
        SaveSettings();
        _log.SetEnabled(enabled);
        if (enabled)
            _log.Write("Логирование: включено");
    }

    private void SelectLanguage(string language)
    {
        if (_settings.Language == language) return;
        _settings.Language = language;
        _strings = Strings.Load(language, _log.Write);
        SaveSettings();
        RebuildMenu();
    }

    // ---- Питание ----

    private void SetShutdownTimer(int minutes)
    {
        _settings.Power.SetShutdownTimer(minutes);
        CommitPower();
    }

    private void SetKeepAwake(string mode)
    {
        _settings.Power.SetKeepAwake(mode);
        CommitPower();
    }

    private void SetOverheat(bool enabled)
    {
        _settings.Power.OverheatProtection = enabled;
        CommitPower();
    }

    private void SetOverheatTemp(float temp)
    {
        _settings.Power.OverheatTemp = temp;
        CommitPower();
    }

    private void SetOverheatSeconds(int seconds)
    {
        _settings.Power.OverheatSeconds = seconds;
        CommitPower();
    }

    private void CommitPower()
    {
        _hardware?.ConfigurePower();
        SaveSettings();
        _settingsForm?.ReloadPower();
        RebuildMenu();
    }

    private void SetShutdownTimerCustom()
    {
        var minutes = NumberInputForm.Ask(_strings.T("power.shutdown"),
            _strings.T("power.askShutdown"), 45, 1, 24 * 60, _strings.T("common.cancel"));
        if (minutes is { } value)
            SetShutdownTimer((int)value);
    }

    private void SetKeepAwakeCustom()
    {
        var minutes = NumberInputForm.Ask(_strings.T("power.keepAwake"),
            _strings.T("power.askKeepAwake"), 45, 1, 24 * 60, _strings.T("common.cancel"));
        if (minutes is { } value)
            SetKeepAwake($"M{(int)value}");
    }

    private void SetOverheatTempCustom()
    {
        var temp = NumberInputForm.Ask(_strings.T("power.threshold"),
            _strings.T("power.askThreshold"), (decimal)_settings.Power.OverheatTemp,
            50, 115, _strings.T("common.cancel"));
        if (temp is { } value)
            SetOverheatTemp((float)value);
    }

    private void SetOverheatSecondsCustom()
    {
        var minutes = NumberInputForm.Ask(_strings.T("power.duration"),
            _strings.T("power.askDuration"), _settings.Power.OverheatSeconds / 60m,
            1, 60, _strings.T("common.cancel"));
        if (minutes is { } value)
            SetOverheatSeconds((int)value * 60);
    }

    private void OnPowerExpired() => _uiContext?.Post(_ =>
    {
        if (_exitRequested || _hardware?.ApplyExpirations() != true) return;
        SaveSettings();
        _settingsForm?.ReloadPower();
        RebuildMenu();
    }, null);

    private void OnPowerFailed(string details) => _uiContext?.Post(_ =>
    {
        if (!_exitRequested) Warn(_strings.T("power.failed", details));
    }, null);

    private void ShowAbout()
    {
        using var about = new AboutForm(_strings);
        about.ShowDialog();
    }

    private async void ResetSettings()
    {
        if (MessageBox.Show(_strings.T("reset.confirm"), "Anti Heat Guard",
            MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
            await ReplaceSettingsAsync(null);
    }

    /// <summary>Сохраняет весь текущий профиль настроек в выбранный JSON-файл.</summary>
    private async void ExportSettings()
    {
        using var dialog = new SaveFileDialog
        {
            Title = _strings.T("settings.exportTitle"),
            Filter = "JSON (*.json)|*.json",
            FileName = "AntiHeatGuard-settings.json",
            AddExtension = true
        };
        if (dialog.ShowDialog() != DialogResult.OK) return;

        try
        {
            await SettingsTransfer.ExportAsync(_settings, dialog.FileName);
            if (_exitRequested) return;
            _log.Write($"Настройки сохранены в {dialog.FileName}");
            MessageBox.Show(_strings.T("settings.exportOk", dialog.FileName),
                "Anti Heat Guard", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception error)
        {
            MessageBox.Show(_strings.T("settings.exportError", error.Message),
                "Anti Heat Guard", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    /// <summary>Загружает профиль настроек из JSON-файла и применяет всё сразу.</summary>
    private async void ImportSettings()
    {
        using var dialog = new OpenFileDialog
        {
            Title = _strings.T("settings.importTitle"),
            Filter = "JSON (*.json)|*.json"
        };
        if (dialog.ShowDialog() != DialogResult.OK) return;

        await ReplaceSettingsAsync(dialog.FileName);
    }

    private async Task ReplaceSettingsAsync(string? path)
    {
        var error = await _configuration!.ReplaceAsync(path, ApplyLoadedSettings);
        if (_exitRequested) return;
        if (error is not null) Warn(_strings.T("settings.partial", error));
        else if (path is not null)
            MessageBox.Show(_strings.T("settings.importOk", path), "Anti Heat Guard",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
    }

    private void ApplyLoadedSettings()
    {
        // Открытая форма содержит снимок прежних настроек. Не даём OK записать его поверх импорта.
        if (_settingsForm is { IsDisposed: false } form) form.DialogResult = DialogResult.Cancel;
        _strings = Strings.Load(_settings.Language, _log.Write);
        UiTheme.Configure(_settings.UiTransparency, _settings.UiAccent);
        _mode = TrayPresentation.ParseMode(_settings.Mode);
        _log.SetEnabled(_settings.LoggingEnabled);
        _settings.ApplyTo(Readings);
        _settings.ApplyToFans(FanReadings);
        _hardware?.InitializeCooling();
        foreach (var fan in FanReadings) fan.Localize(_strings);
        _widget?.Hide();
        UpdateVisible();
        ApplyMode();
        Refresh();
        _monitor?.Configure(_settings.ProfileGroups);
        if (_monitor?.CurrentMatch is { } match && _settings.ProfileGroups.Any(g => g.ProfileName == match))
            Cooling?.ApplyDesiredMode(match);
        _hardware?.ConfigurePower(restore: true);
        RebuildMenu();
    }

    private void SaveSettings() => _store.QueueSave(_settings);

    private void UpdateVisible() => _visible = TrayPresentation.WidgetRows(AllRows());

    private IDisplayRow[] AllRows() =>
        ((IEnumerable<IDisplayRow>)Readings).Concat(FanReadings).ToArray();

    private void ApplyMode()
    {
        _tray.Sync(_mode, AllRows());
        if (TrayPresentation.ShowsWidget(_mode))
            _widget?.Show();
        else
            _widget?.Hide();
    }

    private void Refresh(bool changed = false)
    {
        if (_exitRequested) return;
        _tray.Refresh(_visible);
        _widget?.Refresh();
        if (changed && _log.Enabled)
        {
            _log.Write(string.Join(" | ",
                Readings.Select(reading => $"{reading.DisplayName}={reading.TemperatureText}")
                    .Concat(FanReadings.Select(fan => $"{fan.DisplayName}={fan.RpmText}"))));
        }
    }

    protected override async void ExitThreadCore()
    {
        if (_exitRequested) return;
        _exitRequested = true;
        Application.Idle -= InitializeOnIdle;
        _stopping.Cancel();
        _configuration?.StopAcceptingChanges();
        try { await StopBackgroundWorkAsync(); }
        finally { base.ExitThreadCore(); }
    }

    private Task StopBackgroundWorkAsync() => _shutdown ??= StopBackgroundWorkCoreAsync();

    private async Task StopBackgroundWorkCoreAsync()
    {
        try
        {
            _updates?.Dispose();
            _hardware?.Detach();
            await _initialization;
            await Task.WhenAll(_hardware?.StopAsync() ?? Task.CompletedTask,
                _monitor?.StopAsync() ?? Task.CompletedTask,
                _configuration?.WaitForIdleAsync() ?? Task.CompletedTask);
            if (_store.ReadError is null) await _store.FlushAsync();
        }
        catch (Exception error)
        {
            Report("Ошибка завершения", error);
            Warn(_strings.T("exit.failed", error.Message));
        }
        finally
        {
            await _log.StopAsync().ConfigureAwait(false);
        }
    }

    private void Report(string message, Exception error)
    {
        Trace.TraceError("{0}: {1}", message, error);
        _log.Write($"{message}: {error.Message}");
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && !_disposed)
        {
            _disposed = true;
            _configuration?.StopAcceptingChanges();
            Application.Idle -= InitializeOnIdle;
            _exitRequested = true;
            _stopping.Cancel();
            if (_monitor is not null) _monitor.MatchChanged -= OnGroupMatchChanged;
            _widget?.Dispose();
            _tray.Dispose();
            _menu.Dispose();
            _ = StopBackgroundWorkAsync();
            _stopping.Dispose();
        }

        base.Dispose(disposing);
    }
}
