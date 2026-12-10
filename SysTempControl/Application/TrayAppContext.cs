using System.Diagnostics;
using System.Text.Json;

namespace SysTempControl;

/// <summary>Координирует Windows Forms, сервис датчиков и пользовательские команды.</summary>
public sealed class TrayAppContext : ApplicationContext
{
    private const int PollIntervalMs = 2000;
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    private readonly SettingsStore _store = SettingsStore.Default;
    private readonly DiagnosticLog _log = new(Path.Combine(AppContext.BaseDirectory, "AntiHeatGuard.log"));
    private readonly TrayIconController _tray = new();
    private readonly CancellationTokenSource _stopping = new();
    private readonly string? _forceMode;
    private Strings _strings = Strings.Load(Strings.DefaultCode);
    private readonly ToolStripMenuItem _startupStatus;

    private AppSettings _settings = new();
    private SensorService? _sensors;
    private FanService? _fans;
    private GroupProfileMonitor? _monitor;
    private PowerService? _power;
    private string? _appliedMode;
    private int _profileQueued;
    private WidgetPresenter? _widget;
    private ContextMenuStrip _menu;
    private IReadOnlyList<IDisplayRow> _visible = Array.Empty<IDisplayRow>();
    private IReadOnlyList<SensorReading> Readings => _sensors?.Readings ?? Array.Empty<SensorReading>();
    private IReadOnlyList<FanReading> FanReadings => _fans?.Readings ?? Array.Empty<FanReading>();
    private Task _initialization = Task.CompletedTask;
    private Task? _shutdown;
    private DisplayMode _mode;
    private SynchronizationContext? _uiContext;
    private int _renderQueued;
    private volatile bool _exitRequested;
    private bool _disposed;

    public TrayAppContext(string? forceMode = null)
    {
        _forceMode = forceMode;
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
            _settings = await _store.LoadAsync();
            if (_exitRequested) return;

            Strings.EnsureDefaultFiles(_log.Write);
            UiTheme.Configure(_settings.UiTransparency, _settings.UiAccent);
            _strings = Strings.Load(_settings.Language, _log.Write);
            _mode = TrayPresentation.ParseMode(_forceMode ?? _settings.Mode);
            _log.SetEnabled(_settings.LoggingEnabled);
            await OpenSensorsAsync();
            await OpenFansAsync();
            if (_exitRequested) return;

            _settings.ApplyTo(Readings);
            _settings.ApplyToFans(FanReadings);
            EnsureDefaultRules();
            var controllable = FanReadings.Where(fan => fan.Controllable).ToArray();
            if (StaticLibrary.EnsureFans(_settings.StaticPresets, controllable))
                SaveSettings();
            ApplyFanMode(ManualModeName(), manual: true);
            UpdateVisible();
            _widget = new WidgetPresenter(_settings, () => _visible, SaveSettings);
            ApplyMode();
            Refresh(force: true);
            RebuildMenu();
            if (_sensors is not null)
            {
                _sensors.TemperaturesChanged += OnReadingsChanged;
                _sensors.StartPolling(PollIntervalMs);
            }
            if (_fans is not null)
            {
                _fans.FansChanged += OnReadingsChanged;
                _fans.StartPolling(PollIntervalMs);
            }
            _monitor = new GroupProfileMonitor(_log.Write);
            _monitor.MatchChanged += OnGroupMatchChanged;
            _monitor.Configure(_settings.ProfileGroups);
            _monitor.StartPolling(5000);
            _power = new PowerService(_log.Write, () => Readings);
            _power.Expired += OnPowerExpired;
            _power.Configure(_settings.Power);
            _power.Start();
            _ = MigrateAutostartAsync(_stopping.Token);
        }
        catch (Exception error)
        {
            if (!_startupStatus.IsDisposed)
                _startupStatus.Text = _strings.T("menu.startupError");
            Report("Ошибка запуска", error);
        }
    }

    /// <summary>Переносит автозапуск со старого имени задачи на новое после переименования.</summary>
    private async Task MigrateAutostartAsync(CancellationToken cancellationToken)
    {
        try
        {
            if (await Autostart.RemoveLegacyAsync(cancellationToken).ConfigureAwait(false))
            {
                _log.Write("Автозапуск: переношу задачу SysTempControl на AntiHeatGuard.");
                var failure = await Autostart.SetAsync(true, cancellationToken).ConfigureAwait(false);
                if (failure is not null)
                    _log.Write($"Автозапуск: не удалось создать задачу — {failure}");
            }
        }
        catch (Exception error)
        {
            Report("Миграция автозапуска", error);
        }
    }

    private async Task OpenSensorsAsync()
    {
        try
        {
            var sensors = await Task.Run(() => new SensorService(_log.Write));
            if (_exitRequested)
                await sensors.StopAsync();
            else
                _sensors = sensors;
        }
        catch (Exception error)
        {
            Report("Датчики недоступны", error);
        }
    }

    private async Task OpenFansAsync()
    {
        try
        {
            var fans = await Task.Run(() => new FanService(_log.Write, _strings.T("fan.name")));
            if (_exitRequested)
                await fans.StopAsync();
            else
                _fans = fans;
        }
        catch (Exception error)
        {
            Report("Вентиляторы недоступны", error);
        }
    }

    /// <summary>
    /// Создаёт правила по умолчанию для управляемых вентиляторов без правил:
    /// первый вентилятор следит за CPU, второй — за GPU, усиление с 75 °C.
    /// Правила создаются выключенными — пользователь включает их в меню сам.
    /// </summary>
    private void EnsureDefaultRules()
    {
        var controllable = FanReadings.Where(fan => fan.Controllable).ToArray();
        if (controllable.Length == 0) return;

        var changed = false;
        var number = 0;
        foreach (var fan in controllable)
        {
            number++;
            if (_settings.FanRules.Any(rule => rule.FanId == fan.Id)) continue;

            var gpu = number > 1;
            var sensor = gpu
                ? Readings.FirstOrDefault(reading => reading.Group == SensorGroup.GpuDiscrete
                    && reading.LegacyId != "gpu-mem")
                : Readings.FirstOrDefault(reading => reading.Group == SensorGroup.Cpu);
            if (sensor is null) continue;

            _settings.FanRules.Add(new FanRule
            {
                FanId = fan.Id,
                SensorId = sensor.Id,
                EnterTemp = 75,
                FullSpeedTemp = gpu ? 105 : 100,
                Enabled = false
            });
            changed = true;
        }

        if (changed)
            SaveSettings();
    }

    private float? TemperatureOf(string sensorId)
    {
        foreach (var reading in Readings)
        {
            if (reading.Id == sensorId || reading.LegacyId == sensorId)
                return reading.Temperature;
        }
        return null;
    }

    private void RebuildMenu()
    {
        var builder = new TrayMenu(_strings);
        var previous = _menu;
        _menu = builder.Build(Readings, FanReadings, _settings,
            _appliedMode ?? ManualModeName(), BuildCommands());
        _tray.SetMenu(_menu);
        previous.Dispose();
    }

    private TrayMenuCommands BuildCommands() => new(SelectSensor, SelectFan, SetRuleBoost, SelectFanMode,
        EditProfiles, EditStaticSpeeds, EditGroups,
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
            _appliedMode ?? ManualModeName(), BuildCommands(), _log.Write);
        form.ShowDialog();
    }

    private void SelectSensor(SensorReading reading, bool enabled)
    {
        reading.Enabled = enabled;
        _settings.CaptureFrom(Readings);
        SaveSettings();
        UpdateVisible();
        _tray.Sync(_mode, AllRows());
        Refresh(force: true);
    }

    private void SelectFan(FanReading fan, bool enabled)
    {
        fan.Enabled = enabled;
        _settings.CaptureFromFans(FanReadings);
        SaveSettings();
        UpdateVisible();
        _tray.Sync(_mode, AllRows());
        Refresh(force: true);
    }

    private void SetRuleBoost(FanRule rule, bool enabled)
    {
        rule.Enabled = enabled;
        SaveSettings();
        _fans?.Configure(_settings.FanRules, TemperatureOf);
        if (enabled)
            _log.Write($"Усиление включено: {rule.FanId} по {rule.SensorId} > {rule.EnterTemp}°");
    }

    /// <summary>Режимы вентиляторов: динамические профили и статические пресеты — единый список.</summary>

    private void SelectFanMode(string name)
    {
        if (ProfileLibrary.Find(_settings.Profiles, name) is null
            && StaticLibrary.Find(_settings.StaticPresets, name) is null) return;
        if (ManualModeName() == name) return;

        if (_monitor?.CurrentMatch is null)
        {
            ApplyFanMode(name, manual: true);
        }
        else
        {
            // Пока запущена программа из группы, авторежим продолжает действовать;
            // ручной выбор сохраняется и включится после её завершения.
            RememberManualMode(name);
            SaveSettings();
            _log.Write($"Режим «{name}» запомнен, сейчас действует авторежим по группе программ");
        }
        RebuildMenu();
    }

    private void EditProfiles()
    {
        using var form = new ProfilesForm(_settings.Profiles, _strings);
        if (form.ShowDialog() != DialogResult.OK) return;

        if (_monitor?.CurrentMatch is null)
        {
            var manual = ManualModeName();
            if (IsStaticMode(manual))
            {
                SaveSettings();
            }
            else
            {
                // Активный профиль могли переименовать или удалить — берём первый оставшийся.
                var profile = ProfileLibrary.Find(_settings.Profiles, manual)
                    ?? _settings.Profiles.FirstOrDefault();
                if (profile is not null)
                    ApplyFanMode(profile.Name, manual: true);
                else
                    SaveSettings();
            }
        }
        else
        {
            ApplyDesiredMode(force: true);
        }
        RebuildMenu();
    }

    private void EditGroups()
    {
        using var form = new GroupsForm(_settings.ProfileGroups, _settings.Profiles,
            _settings.StaticPresets, _strings);
        if (form.ShowDialog() != DialogResult.OK) return;

        SaveSettings();
        // Монитор сам пересчитает совпадение и включит нужный режим.
        _monitor?.Configure(_settings.ProfileGroups);
    }

    private void EditStaticSpeeds()
    {
        var fans = FanReadings.Where(fan => fan.Controllable).ToArray();
        using var form = new StaticSpeedsForm(_settings.StaticPresets, fans, _strings);
        if (form.ShowDialog() != DialogResult.OK) return;

        SaveSettings();
        // Если сейчас действует статический режим — переприменяем новые скорости.
        if (_appliedMode is { Length: > 0 } name && IsStaticMode(name))
            ApplyFanMode(name, manual: _monitor?.CurrentMatch is null);
    }

    /// <summary>Ручной выбор: статика приоритетнее — пока она выбрана, динамический профиль ждёт.</summary>
    private string ManualModeName() =>
        _settings.ActiveStaticPreset is { Length: > 0 } name ? name : _settings.ActiveProfile;

    /// <summary>Статический режим — когда имя есть только среди пресетов (динамика важнее при совпадении имён).</summary>
    private bool IsStaticMode(string name) =>
        StaticLibrary.Find(_settings.StaticPresets, name) is not null
        && ProfileLibrary.Find(_settings.Profiles, name) is null;

    private void RememberManualMode(string name)
    {
        if (IsStaticMode(name))
        {
            _settings.ActiveStaticPreset = name;
        }
        else
        {
            _settings.ActiveProfile = name;
            _settings.ActiveStaticPreset = "";
        }
    }

    /// <summary>
    /// Применяет режим, выбранный группами программ либо вручную.
    /// force нужен, когда числа профиля или скорости поменяли без смены имени.
    /// </summary>
    private void ApplyDesiredMode(bool force = false)
    {
        var desired = _monitor?.CurrentMatch ?? ManualModeName();
        if (!force && desired == _appliedMode) return;

        ApplyFanMode(desired, manual: false);
        RebuildMenu();
    }

    /// <summary>
    /// Включает режим вентиляторов: динамический профиль (правила по температуре)
    /// или статический пресет (фиксированные скорости). Динамика важнее при совпадении имён.
    /// </summary>
    private void ApplyFanMode(string name, bool manual)
    {
        var profile = ProfileLibrary.Find(_settings.Profiles, name);
        var preset = profile is null ? StaticLibrary.Find(_settings.StaticPresets, name) : null;
        if (profile is null && preset is null)
        {
            // Имя пропало (переименовано или удалено) — первый динамический профиль.
            profile = _settings.Profiles.FirstOrDefault();
            if (profile is null) return;
            name = profile.Name;
        }

        _appliedMode = name;
        var controllable = FanReadings.Where(fan => fan.Controllable).ToArray();
        if (preset is not null)
        {
            if (manual)
                _settings.ActiveStaticPreset = name;
            var speeds = StaticLibrary.SpeedsOf(preset, controllable);
            SaveSettings();
            _fans?.SetStaticSpeeds(speeds);
            _log.Write($"Режим вентиляторов{(manual ? "" : " (авто)")}: {name} (фикс.) — " +
                string.Join(", ", controllable.Select(fan => $"{fan.DisplayName}={speeds[fan.Id]}%")));
        }
        else
        {
            if (manual)
            {
                _settings.ActiveProfile = name;
                _settings.ActiveStaticPreset = "";
            }
            ProfileLibrary.Apply(profile!, _settings.FanRules);
            SaveSettings();
            _fans?.SetStaticSpeeds(null);
            _fans?.Configure(_settings.FanRules, TemperatureOf);
            _log.Write($"Режим вентиляторов{(manual ? "" : " (авто)")}: {name} — порог {profile!.EnterTemp}°, " +
                $"{profile.MinPercent}-{profile.MaxPercent}%, база {profile.BaselinePercent}%, " +
                $"включение {profile.ArmSeconds}с, удержание {profile.ReleaseSeconds}с");
        }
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
        Refresh(force: true);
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
        _settings.Power.ShutdownAt = minutes > 0 ? DateTime.Now.AddMinutes(minutes) : null;
        SaveSettings();
        _power?.Configure(_settings.Power);
        RebuildMenu();
        _log.Write(minutes > 0
            ? $"Таймер выключения: через {minutes} мин"
            : "Таймер выключения отменён");
    }

    private void SetKeepAwake(string mode)
    {
        _settings.Power.KeepAwake = mode;
        _settings.Power.KeepAwakeUntil =
            mode.StartsWith('M') && int.TryParse(mode[1..], out var minutes)
                ? DateTime.Now.AddMinutes(minutes)
                : null;
        SaveSettings();
        _power?.Configure(_settings.Power);
        RebuildMenu();
        _log.Write($"Бодрствование: {mode}");
    }

    private void SetOverheat(bool enabled)
    {
        _settings.Power.OverheatProtection = enabled;
        SaveSettings();
        _log.Write(enabled ? "Защита от перегрева: включена" : "Защита от перегрева: выключена");
    }

    private void SetOverheatTemp(float temp)
    {
        _settings.Power.OverheatTemp = temp;
        SaveSettings();
        RebuildMenu();
    }

    private void SetOverheatSeconds(int seconds)
    {
        _settings.Power.OverheatSeconds = seconds;
        SaveSettings();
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

    /// <summary>Таймер сработал или бодрствование истекло (приходит на UI-потоке).</summary>
    private void OnPowerExpired()
    {
        if (_exitRequested) return;
        SaveSettings();
        RebuildMenu();
    }

    private void ShowAbout()
    {
        using var about = new AboutForm(_strings);
        about.ShowDialog();
    }

    /// <summary>
    /// Полный сброс на рекомендуемые настройки: все датчики и вентиляторы показаны,
    /// оба правила усиления включены, режим «Оптимальный», автозапуск включён.
    /// Язык и положение виджета сохраняются. Спрашивает подтверждение.
    /// </summary>
    private void ResetSettings()
    {
        var answer = MessageBox.Show(_strings.T("reset.confirm"),
            "Anti Heat Guard", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
        if (answer != DialogResult.Yes) return;

        _settings.DisabledSensorIds = [];
        _settings.DisabledFanIds = [];
        _settings.FanRules = [];
        _settings.Profiles = ProfileLibrary.Defaults();
        _settings.ProfileGroups = [];
        _settings.StaticPresets = StaticLibrary.Defaults();
        _settings.ActiveProfile = ProfileLibrary.Optimal;
        _settings.ActiveStaticPreset = "";
        _settings.Mode = "Tray";
        _settings.WidgetStyle = "Full";
        _settings.WidgetTopMost = true;
        _settings.LoggingEnabled = false;
        _settings.Power = new PowerSettings();
        _log.SetEnabled(false);

        // Списки пустые — Apply* включит все строки, Ensure* создаст дефолты.
        _settings.ApplyTo(Readings);
        _settings.ApplyToFans(FanReadings);
        EnsureDefaultRules();
        foreach (var rule in _settings.FanRules)
            rule.Enabled = true;
        var controllable = FanReadings.Where(fan => fan.Controllable).ToArray();
        StaticLibrary.EnsureFans(_settings.StaticPresets, controllable);

        _mode = DisplayMode.Tray;
        ApplyFanMode(ProfileLibrary.Optimal, manual: true);
        _widget?.SetStyle();
        _widget?.SetTopMost();
        UpdateVisible();
        ApplyMode();
        Refresh(force: true);
        _monitor?.Configure(_settings.ProfileGroups);
        _power?.Configure(_settings.Power);
        RebuildMenu();
        EnableAutostart();
        _log.Write("Настройки сброшены на рекомендуемые");
    }

    /// <summary>Сохраняет весь текущий профиль настроек в выбранный JSON-файл.</summary>
    private void ExportSettings()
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
            File.WriteAllText(dialog.FileName, JsonSerializer.Serialize(_settings, JsonOptions));
            _log.Write($"Настройки сохранены в {dialog.FileName}");
            MessageBox.Show(_strings.T("settings.exportOk", dialog.FileName),
                "Anti Heat Guard", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
        {
            MessageBox.Show(_strings.T("settings.exportError", error.Message),
                "Anti Heat Guard", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    /// <summary>Загружает профиль настроек из JSON-файла и применяет всё сразу.</summary>
    private void ImportSettings()
    {
        using var dialog = new OpenFileDialog
        {
            Title = _strings.T("settings.importTitle"),
            Filter = "JSON (*.json)|*.json"
        };
        if (dialog.ShowDialog() != DialogResult.OK) return;

        AppSettings imported;
        try
        {
            imported = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(dialog.FileName))
                ?? throw new JsonException("empty file");
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
        {
            MessageBox.Show(_strings.T("settings.importError", error.Message),
                "Anti Heat Guard", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        SettingsNormalization.Apply(imported);
        ApplyImported(imported);
        _log.Write($"Настройки загружены из {dialog.FileName}");
        MessageBox.Show(_strings.T("settings.importOk", dialog.FileName),
            "Anti Heat Guard", MessageBoxButtons.OK, MessageBoxIcon.Information);
    }

    /// <summary>Переносит импортированные настройки и переприменяет все подсистемы.</summary>
    private void ApplyImported(AppSettings imported)
    {
        _settings.CopyFrom(imported);
        _strings = Strings.Load(_settings.Language, _log.Write);
        UiTheme.Configure(_settings.UiTransparency, _settings.UiAccent);
        _mode = TrayPresentation.ParseMode(_settings.Mode);
        _log.SetEnabled(_settings.LoggingEnabled);
        _settings.ApplyTo(Readings);
        _settings.ApplyToFans(FanReadings);
        EnsureDefaultRules();
        var controllable = FanReadings.Where(fan => fan.Controllable).ToArray();
        StaticLibrary.EnsureFans(_settings.StaticPresets, controllable);
        ApplyFanMode(ManualModeName(), manual: true);
        _widget?.SetStyle();
        _widget?.SetTopMost();
        UpdateVisible();
        ApplyMode();
        Refresh(force: true);
        _monitor?.Configure(_settings.ProfileGroups);
        _power?.Configure(_settings.Power);
        RebuildMenu();
    }

    private async void EnableAutostart()
    {
        try
        {
            var error = await Autostart.SetAsync(true, _stopping.Token);
            if (error is not null)
                _log.Write($"Автозапуск не включён: {error}");
        }
        catch (OperationCanceledException) when (_stopping.IsCancellationRequested)
        {
        }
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

    private void OnReadingsChanged()
    {
        var ui = _uiContext;
        if (ui is null || _exitRequested || Interlocked.Exchange(ref _renderQueued, 1) != 0) return;
        ui.Post(_ =>
        {
            Interlocked.Exchange(ref _renderQueued, 0);
            if (!_exitRequested)
                Refresh();
        }, null);
    }

    private void Refresh(bool force = false)
    {
        var changed = _sensors?.ApplyLatest() == true;
        changed |= _fans?.ApplyLatest() == true;
        if (!force && !changed) return;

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
        try { await StopBackgroundWorkAsync(); }
        finally { base.ExitThreadCore(); }
    }

    private Task StopBackgroundWorkAsync() => _shutdown ??= StopBackgroundWorkCoreAsync();

    private async Task StopBackgroundWorkCoreAsync()
    {
        try
        {
            await _initialization.ConfigureAwait(false);
            _monitor?.Dispose();
            _power?.Dispose();
            await Task.WhenAll(_sensors?.StopAsync() ?? Task.CompletedTask,
                _fans?.StopAsync() ?? Task.CompletedTask,
                _store.FlushAsync(), Autostart.WaitForIdleAsync()).ConfigureAwait(false);
        }
        catch (Exception error)
        {
            Report("Ошибка завершения", error);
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
            Application.Idle -= InitializeOnIdle;
            _exitRequested = true;
            _stopping.Cancel();
            if (_sensors is not null)
                _sensors.TemperaturesChanged -= OnReadingsChanged;
            if (_fans is not null)
                _fans.FansChanged -= OnReadingsChanged;
            if (_monitor is not null)
                _monitor.MatchChanged -= OnGroupMatchChanged;
            if (_power is not null)
                _power.Expired -= OnPowerExpired;
            _widget?.Dispose();
            _tray.Dispose();
            _menu.Dispose();
            _ = StopBackgroundWorkAsync();
            _stopping.Dispose();
        }

        base.Dispose(disposing);
    }
}
