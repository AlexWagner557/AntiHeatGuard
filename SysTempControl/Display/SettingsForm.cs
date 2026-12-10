namespace SysTempControl;

/// <summary>
/// Окно настроек в стиле Windows 11: вкладки, акриловый фон (если позволяет
/// ОС), палитра подхватывает системную тёмную/светлую тему. Изменения
/// применяются по OK; «Отмена» ничего не меняет. Автозапуск и кнопки
/// профилей/экспорта действуют сразу.
/// </summary>
internal sealed class SettingsForm : Form
{
    private const int PageWidth = 596;

    private readonly Strings _strings;
    private readonly AppSettings _settings;
    private readonly DisplayMode _mode;
    private readonly string _appliedMode;
    private readonly TrayMenuCommands _commands;
    private readonly Action<string> _log;
    private readonly List<Control> _pages = [];
    private readonly List<Button> _tabs = [];
    private readonly Panel _content = new() { Dock = DockStyle.Fill, Padding = new Padding(10), AutoScroll = true };

    // Датчики
    private readonly List<(SensorReading Row, CheckBox Box)> _sensorBoxes = [];
    private RadioButton _modeTray = null!, _modeWidget = null!, _modeBoth = null!;
    private RadioButton _styleFull = null!, _styleH = null!, _styleV = null!;
    private CheckBox _topmost = null!;

    // Вентиляторы
    private readonly List<(FanReading Row, CheckBox Box)> _fanBoxes = [];
    private readonly List<(FanRule Rule, CheckBox Box)> _ruleBoxes = [];
    private ComboBox _modeCombo = null!;
    private List<string> _modeNames = [];

    // Питание
    private RadioButton _shutNone = null!, _shutIn = null!, _shutAt = null!;
    private NumericUpDown _shutMinutes = null!;
    private DateTimePicker _shutTime = null!;
    private RadioButton _awakeDefault = null!, _awakeForever = null!, _awakeFor = null!;
    private NumericUpDown _awakeMinutes = null!;
    private CheckBox _overheatOn = null!;
    private NumericUpDown _overTemp = null!, _overMinutes = null!;

    // Общие
    private CheckBox _autostart = null!;
    private ComboBox _language = null!;
    private CheckBox _logging = null!;
    private CheckBox _acrylic = null!;
    private Panel _accentSwatch = null!;
    private Color? _accentColor;

    private sealed record LanguageItem(string Code, string Name)
    {
        public override string ToString() => Name;
    }

    internal SettingsForm(Strings strings, AppSettings settings,
        IReadOnlyList<SensorReading> readings, IReadOnlyList<FanReading> fans,
        DisplayMode mode, string appliedMode, TrayMenuCommands commands, Action<string> log)
    {
        _strings = strings;
        _settings = settings;
        _mode = mode;
        _appliedMode = appliedMode;
        _commands = commands;
        _log = log;

        Text = T("settings.title");
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(660, 620);

        var root = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 3 };
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 46));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 50));
        Controls.Add(root);

        var tabStrip = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            Padding = new Padding(10, 8, 10, 0)
        };
        root.Controls.Add(tabStrip, 0, 0);
        root.Controls.Add(_content, 0, 1);

        AddTab(tabStrip, T("settings.tabSensors"), BuildSensorsPage(readings));
        AddTab(tabStrip, T("settings.tabFans"), BuildFansPage(readings, fans));
        AddTab(tabStrip, T("settings.tabProfiles"), BuildProfilesPage());
        AddTab(tabStrip, T("settings.tabPower"), BuildPowerPage());
        AddTab(tabStrip, T("settings.tabGeneral"), BuildGeneralPage());

        var buttons = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.RightToLeft,
            Padding = new Padding(10, 8, 10, 8)
        };
        var ok = new Button { Text = "OK", DialogResult = DialogResult.OK, Width = 110, Height = 32 };
        var cancel = new Button { Text = T("common.cancel"), DialogResult = DialogResult.Cancel, Width = 110, Height = 32 };
        buttons.Controls.Add(ok);
        buttons.Controls.Add(cancel);
        root.Controls.Add(buttons, 0, 2);
        AcceptButton = ok;
        CancelButton = cancel;
        ok.Click += (_, _) => Commit();

        UiTheme.Paint(this);
        // Образец цвета красим после общей темы: панелям тема ставит прозрачность.
        _accentSwatch.BackColor = _accentColor ?? UiTheme.AccentColor;
        SelectTab(0);
        _ = LoadAutostartAsync();
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        UiTheme.ApplyBackdrop(this);
    }

    /// <summary>Прокрутка содержимого вкладки в самый низ (диагностика компоновки).</summary>
    internal void ScrollContentToEnd()
    {
        var rectangle = _content.DisplayRectangle;
        _content.AutoScrollPosition = new Point(0, rectangle.Height - _content.ClientSize.Height);
    }

    private string T(string key) => _strings.T(key);
    private string T(string key, params object[] args) => _strings.T(key, args);

    // ---- каркас вкладок ----

    private void AddTab(FlowLayoutPanel strip, string title, Control page)
    {
        var index = _pages.Count;
        var button = new Button
        {
            Text = title,
            AutoSize = true,
            Height = 32,
            Margin = new Padding(0, 0, 8, 0),
            Padding = new Padding(12, 0, 12, 0)
        };
        button.Click += (_, _) => SelectTab(index);
        strip.Controls.Add(button);
        _tabs.Add(button);

        page.Visible = false;
        page.Dock = DockStyle.Top;
        _content.Controls.Add(page);
        _pages.Add(page);
    }

    internal void SelectTab(int index)
    {
        for (var i = 0; i < _pages.Count; i++)
        {
            _pages[i].Visible = i == index;
            _tabs[i].BackColor = i == index ? UiTheme.Accent : UiTheme.Card;
            _tabs[i].ForeColor = i == index ? UiTheme.AccentInk : UiTheme.Ink;
        }
        if (_pages[index] is { } page)
            _content.ScrollControlIntoView(page);
    }

    private static TableLayoutPanel Page()
    {
        // Табличная раскладка: единственная колонка на 100 % ширины гарантирует,
        // что все карточки выровнены (FlowLayoutPanel сжимал их до содержимого).
        var page = new TableLayoutPanel
        {
            AutoSize = true,
            ColumnCount = 1,
            GrowStyle = TableLayoutPanelGrowStyle.AddRows,
            Width = PageWidth
        };
        page.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        return page;
    }

    private FlowLayoutPanel Card(string title, params Control[] controls)
    {
        var card = new FlowLayoutPanel
        {
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            AutoSize = true,
            // Ширину задаёт ячейка таблицы страницы (колонка 100 %).
            Dock = DockStyle.Fill,
            Padding = new Padding(14, 12, 14, 12),
            Margin = new Padding(0, 0, 0, 12),
            BackColor = UiTheme.Card,
            Tag = "card" // тема не должна делать карточку прозрачной
        };
        // Скруглённые углы карточки, как у панелей Windows 11.
        card.Resize += (_, _) =>
        {
            if (card.Width <= 0 || card.Height <= 0) return;
            var previous = card.Region;
            card.Region = new Region(RoundedRectanglePath.Create(
                new Rectangle(0, 0, card.Width, card.Height), 8));
            previous?.Dispose();
        };
        card.Controls.Add(new Label
        {
            Text = title,
            AutoSize = true,
            ForeColor = UiTheme.IsDark ? Color.FromArgb(147, 197, 253) : UiTheme.Accent,
            Font = new Font(Font, FontStyle.Bold),
            Margin = new Padding(0, 0, 0, 8)
        });
        foreach (var control in controls)
        {
            control.Margin = new Padding(0, 0, 0, 8);
            card.Controls.Add(control);
        }
        return card;
    }

    private static FlowLayoutPanel Row(params Control[] controls)
    {
        var row = new FlowLayoutPanel
        {
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            AutoSize = true,
            Margin = new Padding(0)
        };
        foreach (var control in controls)
        {
            control.Margin = new Padding(0, 0, 8, 0);
            if (control is Label label)
            {
                label.AutoSize = true;
                label.Margin = new Padding(0, 4, 8, 0);
            }
            row.Controls.Add(control);
        }
        return row;
    }

    private Label Hint(string text) => new()
    {
        Text = text,
        AutoSize = true,
        MaximumSize = new Size(PageWidth - 48, 0),
        ForeColor = UiTheme.Dim
    };

    private static RadioButton Radio(string label, bool on) =>
        new() { Text = label, Checked = on, AutoSize = true };

    /// <summary>Связывает радиокнопки из разных строк в одну группу (родители разные).</summary>
    private static void Link(params RadioButton[] radios)
    {
        foreach (var radio in radios)
            radio.CheckedChanged += (_, _) =>
            {
                if (!radio.Checked) return;
                foreach (var other in radios)
                    if (other != radio)
                        other.Checked = false;
            };
    }

    private static NumericUpDown Number(decimal value, decimal min, decimal max) => new()
    {
        Minimum = min,
        Maximum = max,
        Value = decimal.Clamp(value, min, max),
        Width = 76
    };

    // ---- вкладка «Датчики» ----

    private Control BuildSensorsPage(IReadOnlyList<SensorReading> readings)
    {
        var page = Page();

        var sensorCard = Card(T("settings.sensorsCard"));
        var labels = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var reading in readings)
        {
            var occurrence = labels.GetValueOrDefault(reading.DisplayName) + 1;
            labels[reading.DisplayName] = occurrence;
            var label = occurrence == 1 ? reading.DisplayName : $"{reading.DisplayName} ({occurrence})";
            var box = new CheckBox { Text = label, Checked = reading.Enabled, AutoSize = true };
            _sensorBoxes.Add((reading, box));
            box.Margin = new Padding(0, 0, 0, 8);
            sensorCard.Controls.Add(box);
        }
        page.Controls.Add(sensorCard);

        _modeTray = Radio(T("display.tray"), _mode == DisplayMode.Tray);
        _modeWidget = Radio(T("display.widget"), _mode == DisplayMode.Widget);
        _modeBoth = Radio(T("display.both"), _mode == DisplayMode.TrayAndWidget);
        _styleFull = Radio(T("style.full"), _settings.WidgetStyle == "Full");
        _styleH = Radio(T("style.compactH"), _settings.WidgetStyle == "CompactH");
        _styleV = Radio(T("style.compactV"), _settings.WidgetStyle == "CompactV");
        _topmost = new CheckBox { Text = T("menu.topmost"), Checked = _settings.WidgetTopMost, AutoSize = true };
        page.Controls.Add(Card(T("settings.displayCard"),
            Row(_modeTray, _modeWidget, _modeBoth),
            Row(_styleFull, _styleH, _styleV),
            _topmost));
        return page;
    }

    // ---- вкладка «Вентиляторы» ----

    private Control BuildFansPage(IReadOnlyList<SensorReading> readings, IReadOnlyList<FanReading> fans)
    {
        var page = Page();

        var fansCard = Card(T("menu.fans"));
        foreach (var fan in fans)
        {
            var box = new CheckBox { Text = fan.DisplayName, Checked = fan.Enabled, AutoSize = true };
            _fanBoxes.Add((fan, box));
            box.Margin = new Padding(0, 0, 0, 8);
            fansCard.Controls.Add(box);
        }
        page.Controls.Add(fansCard);

        var choices = new List<(string Label, string Name)>();
        choices.AddRange(_settings.Profiles.Select(profile => (_strings.ModeName(profile.Name), profile.Name)));
        if (fans.Any(fan => fan.Controllable))
            choices.AddRange(_settings.StaticPresets.Select(preset =>
                ($"{_strings.ModeName(preset.Name)} {T("menu.fixedTag")}", preset.Name)));
        _modeNames = choices.Select(choice => choice.Name).ToList();
        _modeCombo = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 260 };
        foreach (var (label, _) in choices)
            _modeCombo.Items.Add(label);
        var current = _modeNames.IndexOf(_appliedMode);
        _modeCombo.SelectedIndex = current >= 0 ? current : 0;
        page.Controls.Add(Card(T("menu.mode"), _modeCombo));

        var rules = _settings.FanRules
            .Where(rule => fans.Any(fan => fan.Id == rule.FanId && fan.Controllable))
            .ToArray();
        if (rules.Length > 0)
        {
            var rulesCard = Card(T("menu.rules"));
            foreach (var rule in rules)
            {
                var fan = fans.First(fan => fan.Id == rule.FanId);
                var sensor = readings.FirstOrDefault(reading => reading.Id == rule.SensorId);
                var sensorName = sensor?.ShortName ?? rule.SensorId;
                var label = $"{fan.DisplayName}: {sensorName} > {rule.EnterTemp:F0}° → {rule.MinPercent:F0}-{rule.MaxPercent:F0}%";
                var box = new CheckBox { Text = label, Checked = rule.Enabled, AutoSize = true };
                _ruleBoxes.Add((rule, box));
                box.Margin = new Padding(0, 0, 0, 8);
                rulesCard.Controls.Add(box);
            }
            page.Controls.Add(rulesCard);
        }

        // Настройка режимов и скоростей — это настройки вентиляторов.
        var editProfiles = new Button { Text = T("menu.editProfiles"), Width = 260, Height = 32 };
        editProfiles.Click += (_, _) => _commands.EditProfiles();
        var tuning = Card(T("settings.fanTuning"), editProfiles);
        if (fans.Any(fan => fan.Controllable))
        {
            var editSpeeds = new Button { Text = T("menu.editSpeeds"), Width = 260, Height = 32 };
            editSpeeds.Click += (_, _) => _commands.EditStaticSpeeds();
            tuning.Controls.Add(editSpeeds);
        }
        page.Controls.Add(tuning);
        return page;
    }

    // ---- вкладка «Профили и группы» ----

    private Control BuildProfilesPage()
    {
        var page = Page();
        var editGroups = new Button { Text = T("menu.editGroups"), Width = 260, Height = 32 };
        // Уже созданные группы видны сразу, без открытия редактора.
        var groupsList = new ListBox
        {
            Width = 540,
            Height = 132,
            IntegralHeight = false,
            BorderStyle = BorderStyle.FixedSingle // тонкая рамка под тёмную тему
        };
        var emptyHint = Hint(T("settings.noGroups"));
        RefreshGroups();
        editGroups.Click += (_, _) =>
        {
            _commands.EditGroups();
            RefreshGroups(); // редактор применяет изменения сразу — обновляем список
        };
        page.Controls.Add(Card(T("settings.tabProfiles"), editGroups,
            Hint(T("settings.profilesHint")), groupsList, emptyHint));
        return page;

        void RefreshGroups()
        {
            groupsList.Items.Clear();
            foreach (var group in _settings.ProfileGroups)
                groupsList.Items.Add(group.ProfileName is { Length: > 0 } profile
                    ? $"{group.Name} → {profile}"
                    : group.Name);
            groupsList.Visible = _settings.ProfileGroups.Count > 0;
            emptyHint.Visible = _settings.ProfileGroups.Count == 0;
        }
    }

    // ---- вкладка «Питание» ----

    private Control BuildPowerPage()
    {
        var page = Page();
        var power = _settings.Power;

        // Выключение ПК
        var remaining = power.ShutdownAt is { } at
            ? Math.Max(1, (int)Math.Round((at - DateTime.Now).TotalMinutes)) : 45;
        _shutNone = Radio(T("power.shutdownNone"), power.ShutdownAt is null);
        _shutIn = Radio(T("power.shutdownIn"), power.ShutdownAt is not null);
        _shutMinutes = Number(remaining, 1, 24 * 60);
        _shutAt = Radio(T("power.shutdownAtTime"), false);
        _shutTime = new DateTimePicker
        {
            Format = DateTimePickerFormat.Time,
            ShowUpDown = true,
            Width = 90,
            Value = DateTime.Now.AddHours(1)
        };
        Link(_shutNone, _shutIn, _shutAt);
        page.Controls.Add(Card(T("power.shutdown"),
            Row(_shutNone),
            Row(_shutIn, _shutMinutes, new Label { Text = T("power.minutesShort") }),
            Row(_shutAt, _shutTime)));

        // Бодрствование
        var awakeCustom = power.KeepAwake is ['M', .. var digits] && int.TryParse(digits, out var custom)
            ? custom : 45;
        _awakeDefault = Radio(T("power.keepDefault"), power.KeepAwake == "Default");
        _awakeForever = Radio(T("power.indefinite"), power.KeepAwake == "Indefinite");
        _awakeFor = Radio(T("power.keepFor"), power.KeepAwake.StartsWith('M'));
        _awakeMinutes = Number(awakeCustom, 1, 24 * 60);
        Link(_awakeDefault, _awakeForever, _awakeFor);
        page.Controls.Add(Card(T("power.keepAwake"),
            Row(_awakeDefault),
            Row(_awakeForever, _awakeFor, _awakeMinutes, new Label { Text = T("power.minutesShort") })));

        // Защита от перегрева
        _overheatOn = new CheckBox { Text = T("power.overheatOn"), Checked = power.OverheatProtection, AutoSize = true };
        _overTemp = Number((decimal)power.OverheatTemp, 50, 115);
        _overMinutes = Number(power.OverheatSeconds / 60m, 1, 60);
        page.Controls.Add(Card(T("power.overheat"),
            _overheatOn,
            Row(new Label { Text = T("power.overheatIf") }, _overTemp, new Label { Text = "°C" },
                new Label { Text = T("power.overheatLonger") }, _overMinutes,
                new Label { Text = T("power.minutesShort") })));
        return page;
    }

    // ---- вкладка «Общие» ----

    private Control BuildGeneralPage()
    {
        var page = Page();

        _autostart = new CheckBox { Text = T("menu.autostart"), AutoSize = true, Enabled = false };
        _autostart.Click += (_, _) => _ = ChangeAutostartAsync();
        _logging = new CheckBox { Text = T("menu.logging"), Checked = _settings.LoggingEnabled, AutoSize = true };
        _language = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 200 };
        foreach (var (code, name) in Strings.Available(_log))
            _language.Items.Add(new LanguageItem(code, name));
        var current = Strings.Available(_log).ToList().FindIndex(entry => entry.Code == _strings.Code);
        _language.SelectedIndex = current >= 0 ? current : 0;
        page.Controls.Add(Card(T("settings.tabGeneral"),
            _autostart,
            _logging,
            Row(new Label { Text = T("menu.language") }, _language)));

        // Оформление: акрил вкл/выкл и цвет акцента с образцом.
        _acrylic = new CheckBox { Text = T("settings.acrylic"), Checked = _settings.UiTransparency, AutoSize = true };
        if (!string.IsNullOrWhiteSpace(_settings.UiAccent))
        {
            try
            {
                _accentColor = ColorTranslator.FromHtml(_settings.UiAccent);
            }
            catch
            {
                _accentColor = null;
            }
        }
        _accentSwatch = new Panel
        {
            Width = 26,
            Height = 26,
            BackColor = _accentColor ?? UiTheme.AccentColor,
            BorderStyle = BorderStyle.FixedSingle,
            Margin = new Padding(0, 2, 8, 0)
        };
        var pick = new Button { Text = T("settings.accentPick"), Width = 110, Height = 30 };
        pick.Click += (_, _) =>
        {
            using var dialog = new ColorDialog
            {
                Color = _accentColor ?? UiTheme.AccentColor,
                FullOpen = true
            };
            if (dialog.ShowDialog(this) == DialogResult.OK)
            {
                _accentColor = dialog.Color;
                _accentSwatch.BackColor = dialog.Color;
            }
        };
        var resetAccent = new Button { Text = T("settings.accentReset"), Width = 130, Height = 30 };
        resetAccent.Click += (_, _) =>
        {
            _accentColor = null;
            _accentSwatch.BackColor = UiTheme.AccentColor;
        };
        page.Controls.Add(Card(T("settings.appearance"),
            _acrylic,
            Row(new Label { Text = T("settings.accent") }, _accentSwatch, pick, resetAccent)));

        var export = new Button { Text = T("menu.export"), Width = 260, Height = 32 };
        export.Click += (_, _) => _commands.ExportSettings();
        var import = new Button { Text = T("menu.import"), Width = 260, Height = 32 };
        import.Click += (_, _) => _commands.ImportSettings();
        var reset = new Button { Text = T("menu.reset"), Width = 260, Height = 32 };
        reset.Click += (_, _) => _commands.ResetSettings();
        var about = new Button { Text = T("menu.about"), Width = 260, Height = 32 };
        about.Click += (_, _) => _commands.ShowAbout();
        page.Controls.Add(Card(T("menu.settings"),
            export, import, reset, about,
            Hint(T("about.version", Application.ProductVersion))));
        return page;
    }

    private async Task LoadAutostartAsync()
    {
        try
        {
            var enabled = await Autostart.IsEnabledAsync();
            if (!IsDisposed)
            {
                _autostart.Checked = enabled;
                _autostart.Enabled = true;
            }
        }
        catch
        {
            // Оставляем выключенным.
        }
    }

    private async Task ChangeAutostartAsync()
    {
        _autostart.Enabled = false;
        try
        {
            var error = await Autostart.SetAsync(_autostart.Checked);
            if (error is not null)
            {
                _log($"Автозапуск: ошибка — {error}");
                _autostart.Checked = await Autostart.IsEnabledAsync();
            }
        }
        catch (Exception error)
        {
            _log($"Автозапуск: ошибка — {error.Message}");
        }
        if (!IsDisposed)
            _autostart.Enabled = true;
    }

    // ---- применение по OK ----

    private void Commit()
    {
        foreach (var (row, box) in _sensorBoxes)
            if (box.Checked != row.Enabled)
                _commands.SelectSensor(row, box.Checked);

        var mode = _modeTray.Checked ? DisplayMode.Tray
            : _modeWidget.Checked ? DisplayMode.Widget : DisplayMode.TrayAndWidget;
        if (mode != _mode)
            _commands.SelectMode(mode);

        var style = _styleFull.Checked ? "Full" : _styleH.Checked ? "CompactH" : "CompactV";
        if (style != _settings.WidgetStyle)
            _commands.SelectStyle(style);
        if (_topmost.Checked != _settings.WidgetTopMost)
            _commands.SetTopMost(_topmost.Checked);

        foreach (var (fan, box) in _fanBoxes)
            if (box.Checked != fan.Enabled)
                _commands.SelectFan(fan, box.Checked);
        foreach (var (rule, box) in _ruleBoxes)
            if (box.Checked != rule.Enabled)
                _commands.SetRuleBoost(rule, box.Checked);
        if (_modeCombo.SelectedIndex >= 0 && _modeNames[_modeCombo.SelectedIndex] != _appliedMode)
            _commands.SelectFanMode(_modeNames[_modeCombo.SelectedIndex]);

        CommitPower();

        if (_language.SelectedItem is LanguageItem language && language.Code != _strings.Code)
            _commands.SelectLanguage(language.Code);
        if (_logging.Checked != _settings.LoggingEnabled)
            _commands.SetLogging(_logging.Checked);

        if (_acrylic.Checked != _settings.UiTransparency)
            _commands.SetTransparency(_acrylic.Checked);
        var accentHex = _accentColor is { } color
            ? $"#{color.R:X2}{color.G:X2}{color.B:X2}" : "";
        if (!string.Equals(accentHex, _settings.UiAccent, StringComparison.OrdinalIgnoreCase))
            _commands.SetAccentTint(accentHex);
    }

    private void CommitPower()
    {
        var power = _settings.Power;

        if (_shutNone.Checked)
        {
            if (power.ShutdownAt is not null)
                _commands.SetShutdownTimer(0);
        }
        else if (_shutIn.Checked)
        {
            _commands.SetShutdownTimer((int)_shutMinutes.Value);
        }
        else
        {
            var at = DateTime.Today + _shutTime.Value.TimeOfDay;
            if (at <= DateTime.Now)
                at = at.AddDays(1);
            var minutes = Math.Max(1, (int)Math.Ceiling((at - DateTime.Now).TotalMinutes));
            _commands.SetShutdownTimer(minutes);
        }

        var keep = _awakeDefault.Checked ? "Default"
            : _awakeForever.Checked ? "Indefinite" : $"M{(int)_awakeMinutes.Value}";
        if (keep != power.KeepAwake)
            _commands.SetKeepAwake(keep);

        if (_overheatOn.Checked != power.OverheatProtection)
            _commands.SetOverheat(_overheatOn.Checked);
        if ((float)_overTemp.Value != power.OverheatTemp)
            _commands.SetOverheatTemp((float)_overTemp.Value);
        if ((int)_overMinutes.Value * 60 != power.OverheatSeconds)
            _commands.SetOverheatSeconds((int)_overMinutes.Value * 60);
    }
}
