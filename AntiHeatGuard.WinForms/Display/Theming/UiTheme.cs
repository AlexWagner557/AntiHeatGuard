using System.Runtime.InteropServices;
using System.Text.Encodings.Web;
using System.Text.Json;
using Microsoft.Win32;

namespace SysTempControl;

/// <summary>
/// Тема интерфейса в духе Windows 11. Тёмная или светлая палитра подхватывается
/// из системы, а сами цвета — из JSON-файлов в папке themes рядом с программой:
/// themes\dark.json и themes\light.json пишутся при первом запуске и правятся
/// без пересборки. Неизвестные или битые значения заменяются встроенными.
/// </summary>
internal static class UiTheme
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        // Читабельная кириллица: файлы правятся людьми.
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    internal static string DirectoryPath => Path.Combine(AppContext.BaseDirectory, "themes");

    private static readonly Dictionary<string, string> DarkDefaults = new(StringComparer.Ordinal)
    {
        // Гамма всплывающих панелей Windows 11 (календарь, уведомления).
        ["theme.name"] = "Тёмная",
        ["Back"] = "#202020",
        ["Card"] = "#2C2C2C",
        ["Field"] = "#1B1B1B",
        ["Border"] = "#454545",
        ["Ink"] = "#FFFFFF",
        ["Dim"] = "#9D9D9D",
        ["Accent"] = "#4CC2FF",
        ["AccentInk"] = "#1A1A1A",
        ["Hot"] = "#F97316",
        ["MenuHover"] = "#3D3D3D"
    };

    private static readonly Dictionary<string, string> LightDefaults = new(StringComparer.Ordinal)
    {
        ["theme.name"] = "Светлая",
        ["Back"] = "#F9F9F9",
        ["Card"] = "#FFFFFF",
        ["Field"] = "#FDFDFD",
        ["Border"] = "#D1D1D1",
        ["Ink"] = "#1B1B1B",
        ["Dim"] = "#5D5D5D",
        ["Accent"] = "#0067C0",
        ["AccentInk"] = "#FFFFFF",
        ["Hot"] = "#F97316",
        ["MenuHover"] = "#DCECFA"
    };

    internal static bool IsDark
    {
        get
        {
            try
            {
                using var key = Registry.CurrentUser.OpenSubKey(
                    @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
                return key?.GetValue("AppsUseLightTheme") is not int light || light == 0;
            }
            catch
            {
                return true;
            }
        }
    }

    private static readonly Lazy<Palette> Current = new(LoadPalette);

    // Настройки оформления: применяются через Configure из AppSettings.
    private static bool _transparency = true;
    private static Color? _accentOverride;

    /// <summary>Подключает настройки оформления: акрил вкл/выкл и цвет акцента.</summary>
    internal static void Configure(bool transparency, string? accentHex)
    {
        _transparency = transparency;
        _accentOverride = null;
        if (!string.IsNullOrWhiteSpace(accentHex))
        {
            try
            {
                _accentOverride = ColorTranslator.FromHtml(accentHex);
            }
            catch
            {
                // Битый цвет игнорируем — акцент из темы.
            }
        }
    }

    internal static bool TransparencyEnabled => _transparency;

    /// <summary>Текущий акцент: из настройки, если задан, иначе из палитры темы.</summary>
    internal static Color AccentColor => _accentOverride ?? Current.Value.Accent;

    /// <summary>Подкраска базового цвета акцентом (0 — без подкраски, 1 — чистый акцент).</summary>
    private static Color Tint(Color baseColor, double amount) => _accentOverride is { } accent
        ? Color.FromArgb(
            baseColor.R + (int)((accent.R - baseColor.R) * amount),
            baseColor.G + (int)((accent.G - baseColor.G) * amount),
            baseColor.B + (int)((accent.B - baseColor.B) * amount))
        : baseColor;

    internal static Color Back => Tint(Current.Value.Back, 0.22);
    internal static Color Card => Tint(Current.Value.Card, 0.10);
    internal static Color Field => Tint(Current.Value.Field, 0.08);
    internal static Color Border => Current.Value.Border;
    internal static Color Ink => Current.Value.Ink;
    internal static Color Dim => Current.Value.Dim;
    internal static Color Accent => AccentColor;
    internal static Color AccentInk => Current.Value.AccentInk;
    internal static Color Hot => Current.Value.Hot;
    internal static Color MenuHover => Tint(Current.Value.MenuHover, 0.15);

    /// <summary>Ключевой цвет прозрачности: именно сквозь него виден акрил.</summary>
    internal static readonly Color AcrylicKey = Color.FromArgb(1, 2, 3);

    // ---- загрузка палитры ----

    private static Palette LoadPalette()
    {
        var defaults = IsDark ? DarkDefaults : LightDefaults;
        var map = new Dictionary<string, string>(defaults, StringComparer.Ordinal);
        try
        {
            Directory.CreateDirectory(DirectoryPath);
            WriteDefault("dark.json", DarkDefaults);
            WriteDefault("light.json", LightDefaults);

            var path = Path.Combine(DirectoryPath, IsDark ? "dark.json" : "light.json");
            if (File.Exists(path)
                && JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(path)) is { } file)
                foreach (var pair in file)
                    map[pair.Key] = pair.Value;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
        {
            // Остаёмся на встроенных цветах.
        }

        return new Palette(key => ParseColor(map, key));
    }

    private static void WriteDefault(string fileName, Dictionary<string, string> defaults)
    {
        var path = Path.Combine(DirectoryPath, fileName);
        if (File.Exists(path)) return;
        try
        {
            File.WriteAllText(path, JsonSerializer.Serialize(defaults, JsonOptions));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
        }
    }

    /// <summary>#RGB/#RRGGBB/#AARRGGBB из файла; при ошибке — встроенный цвет этого ключа.</summary>
    internal static Color ParseColor(Dictionary<string, string> map, string key)
    {
        try
        {
            if (map.TryGetValue(key, out var hex))
                return ColorTranslator.FromHtml(hex);
        }
        catch
        {
            // Падаем на встроенное значение ниже.
        }
        var builtin = IsDark ? DarkDefaults : LightDefaults;
        return builtin.TryGetValue(key, out var fallback)
            ? ColorTranslator.FromHtml(fallback)
            : Color.Magenta;
    }

    private sealed class Palette
    {
        internal Palette(Func<string, Color> color)
        {
            Back = color("Back");
            Card = color("Card");
            Field = color("Field");
            Border = color("Border");
            Ink = color("Ink");
            Dim = color("Dim");
            Accent = color("Accent");
            AccentInk = color("AccentInk");
            Hot = color("Hot");
            MenuHover = color("MenuHover");
        }

        internal Color Back { get; }
        internal Color Card { get; }
        internal Color Field { get; }
        internal Color Border { get; }
        internal Color Ink { get; }
        internal Color Dim { get; }
        internal Color Accent { get; }
        internal Color AccentInk { get; }
        internal Color Hot { get; }
        internal Color MenuHover { get; }
    }

    // ---- DWM: тёмный заголовок и акрил ----

    /// <summary>Тёмный/светлый заголовок окна и акриловый фон (Windows 11); при сбое — сплошной Back.</summary>
    internal static void ApplyBackdrop(Form form)
    {
        try
        {
            var immersive = IsDark ? 1 : 0;
            _ = DwmSetWindowAttribute(form.Handle, DwmwaUseImmersiveDarkMode, ref immersive, sizeof(int));
            if (!_transparency)
            {
                form.BackColor = Back;
                return;
            }
            var backdrop = DwmsbtTransientWindow; // акрил
            if (DwmSetWindowAttribute(form.Handle, DwmwaSystemBackdropType, ref backdrop, sizeof(int)) == 0)
            {
                var margins = new Margins { Left = -1, Right = -1, Top = -1, Bottom = -1 };
                if (DwmExtendFrameIntoClientArea(form.Handle, ref margins) == 0)
                {
                    form.BackColor = AcrylicKey;
                    form.TransparencyKey = AcrylicKey;
                    return;
                }
            }
        }
        catch
        {
            // Старая ОС или отказ DWM — ниже сплошная заливка.
        }
        form.BackColor = Back;
    }

    /// <summary>Контекстное меню в цветах текущей темы со скруглёнными углами (как в Windows 11).</summary>
    internal static ContextMenuStrip CreateMenu()
    {
        var menu = new ContextMenuStrip
        {
            Renderer = new ThemedMenuRenderer(),
            BackColor = Back,
            ForeColor = Ink
        };
        PadItems(menu);
        RoundCorners(menu);
        return menu;
    }

    /// <summary>
    /// Внутренние поля пунктов (как в меню Windows 11): текст и подсветка
    /// не лезут на скруглённые границы. Подменю получают те же отступы
    /// и скругление — пункты добавляются позже, поэтому хук на ItemAdded.
    /// </summary>
    private static void PadItems(ToolStrip strip)
    {
        void Pad(ToolStripItem item)
        {
            item.Margin = new Padding(4, 1, 4, 1);
            if (item is ToolStripMenuItem submenu)
            {
                PadItems(submenu.DropDown);
                RoundCorners(submenu.DropDown);
            }
        }

        strip.ItemAdded += (_, args) =>
        {
            if (args.Item is { } item) Pad(item);
        };
        // Подменю часто наполняют до привязки к родителю — обрабатываем и их.
        foreach (ToolStripItem item in strip.Items)
            Pad(item);
    }

    /// <summary>Скругляет углы выпадающего меню и всех его подменю (радиус 8, как в Windows 11).</summary>
    private static void RoundCorners(ToolStripDropDown menu)
    {
        void Apply(object? sender, EventArgs args)
        {
            if (menu.Width <= 0 || menu.Height <= 0) return;
            var previous = menu.Region;
            menu.Region = new Region(RoundedRectanglePath.Create(
                new Rectangle(0, 0, menu.Width, menu.Height), 8));
            previous?.Dispose();
        }

        menu.Opening += Apply;
        menu.Resize += Apply;
        foreach (ToolStripItem item in menu.Items)
            if (item is ToolStripMenuItem { HasDropDownItems: true } submenu)
                RoundCorners(submenu.DropDown);
    }

    /// <summary>Рекурсивно красит дерево контролов в палитру темы.</summary>
    internal static void Paint(Control control)
    {
        switch (control)
        {
            // Форма прозрачный фон не поддерживает — только сплошной цвет темы.
            case Form:
                control.BackColor = Back;
                control.ForeColor = Ink;
                break;
            case Button button:
                button.FlatStyle = FlatStyle.Flat;
                button.BackColor = button.DialogResult == DialogResult.OK ? Accent : Card;
                button.ForeColor = button.DialogResult == DialogResult.OK ? AccentInk : Ink;
                button.FlatAppearance.BorderColor = Border;
                break;
            case CheckBox or RadioButton or Label or GroupBox:
                control.BackColor = Color.Transparent;
                control.ForeColor = control.Enabled ? Ink : Dim;
                break;
            case NumericUpDown or ComboBox or TextBox or DateTimePicker or ListBox:
                control.BackColor = Field;
                control.ForeColor = Ink;
                // Внутри полей живут системные дочерние контролы — их не красим.
                return;
            default:
                if (control.Tag as string == "card")
                {
                    // Карточки-плашки остаются непрозрачными.
                    control.BackColor = Card;
                }
                else
                {
                    try
                    {
                        control.BackColor = Color.Transparent;
                    }
                    catch (ArgumentException)
                    {
                        // Не всякий контрол умеет прозрачность — тогда сплошной фон темы.
                        control.BackColor = Back;
                    }
                }
                control.ForeColor = Ink;
                break;
        }

        foreach (Control child in control.Controls)
            Paint(child);
    }

    private const int DwmwaUseImmersiveDarkMode = 20;
    private const int DwmwaSystemBackdropType = 38;
    private const int DwmsbtTransientWindow = 3; // акрил

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    [DllImport("dwmapi.dll")]
    private static extern int DwmExtendFrameIntoClientArea(IntPtr hwnd, ref Margins margins);

    [StructLayout(LayoutKind.Sequential)]
    private struct Margins
    {
        public int Left, Right, Top, Bottom;
    }

    private sealed class ThemedMenuRenderer : ToolStripProfessionalRenderer
    {
        internal ThemedMenuRenderer() : base(new ThemedColorTable())
        {
            RoundedEdges = false;
        }

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            e.TextColor = e.Item.Enabled ? Ink : Dim;
            base.OnRenderItemText(e);
        }

        protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
        {
            var bounds = e.Item.ContentRectangle;
            var y = bounds.Top + bounds.Height / 2;
            using var pen = new Pen(Border);
            e.Graphics.DrawLine(pen, bounds.Left + 8, y, bounds.Right - 8, y);
        }
    }

    private sealed class ThemedColorTable : ProfessionalColorTable
    {
        public override Color ToolStripDropDownBackground => Back;
        public override Color MenuBorder => Border;
        public override Color MenuItemBorder => Accent;
        public override Color MenuItemSelected => MenuHover;
        public override Color MenuItemSelectedGradientBegin => MenuHover;
        public override Color MenuItemSelectedGradientEnd => MenuHover;
        public override Color MenuStripGradientBegin => Back;
        public override Color MenuStripGradientEnd => Back;
        public override Color ImageMarginGradientBegin => Back;
        public override Color ImageMarginGradientMiddle => Back;
        public override Color ImageMarginGradientEnd => Back;
        public override Color SeparatorDark => Border;
        public override Color SeparatorLight => Border;
        public override Color ToolStripBorder => Border;
        public override Color CheckBackground => MenuHover;
        public override Color CheckSelectedBackground => MenuHover;
        public override Color CheckPressedBackground => MenuHover;
    }
}
