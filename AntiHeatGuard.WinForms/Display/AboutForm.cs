using System.Diagnostics;
using System.Reflection;

namespace SysTempControl;

/// <summary>Окно «О программе»: версия, разработчики, контакт.</summary>
public sealed class AboutForm : Form
{
    private readonly Icon _windowIcon;
    private readonly Font _bodyFont;
    private readonly Font _titleFont;
    private readonly Font _versionFont;
    private readonly Font _latinFont;

    internal AboutForm(Strings strings)
    {
        var version = Assembly.GetExecutingAssembly()
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
            ?? Assembly.GetExecutingAssembly().GetName().Version?.ToString(3)
            ?? "?";

        Text = strings.T("about.title");
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterScreen;
        AutoScaleMode = AutoScaleMode.Dpi;
        ClientSize = new Size(560, 330);
        BackColor = UiTheme.Back;
        ForeColor = UiTheme.Ink;
        Font = _bodyFont = new Font("Segoe UI", 10F);

        // Иконка приложения (щит с градусником) из exe; при сбое — нарисованный градусник.
        try
        {
            using var extracted = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            Icon = _windowIcon = extracted is not null
                ? (Icon)extracted.Clone()
                : throw new InvalidOperationException();
        }
        catch
        {
            using var bmp = IconRenderer.RenderThermometer();
            Icon = _windowIcon = IconRenderer.CreateOwnedIcon(bmp);
        }

        var orbitron = IconRenderer.DigitsFont;
        _titleFont = new Font(orbitron, 17F, FontStyle.Bold);
        _versionFont = new Font(orbitron, 9F);
        _latinFont = new Font(orbitron, 9.5F);

        var title = new Label
        {
            Text = "Anti Heat Guard",
            Font = _titleFont,
            ForeColor = UiTheme.Ink,
            AutoSize = true,
            Dock = DockStyle.Top
        };

        var versionLabel = new Label
        {
            Text = strings.T("about.version", version.Split('+')[0]),
            Font = _versionFont,
            ForeColor = UiTheme.Dim,
            AutoSize = true,
            Dock = DockStyle.Top,
            Padding = new Padding(0, 4, 0, 0)
        };

        var desc = new Label
        {
            Text = strings.T("about.desc"),
            AutoSize = true,
            Dock = DockStyle.Top,
            Padding = new Padding(0, 12, 0, 0)
        };

        var devs = new Label
        {
            Text = strings.T("about.developers"),
            ForeColor = UiTheme.Dim,
            AutoSize = true,
            Margin = new Padding(0, 0, 6, 0)
        };

        var emailLink = new LinkLabel
        {
            Text = "flynetkot@gmail.com",
            Font = _latinFont,
            AutoSize = true,
            Margin = new Padding(0, 2, 6, 0),
            LinkColor = UiTheme.IsDark ? Color.FromArgb(120, 180, 255) : UiTheme.Accent,
            ActiveLinkColor = UiTheme.Ink,
            VisitedLinkColor = UiTheme.IsDark ? Color.FromArgb(120, 180, 255) : UiTheme.Accent
        };
        emailLink.LinkClicked += (_, _) =>
            Process.Start(new ProcessStartInfo("mailto:flynetkot@gmail.com") { UseShellExecute = true });

        var contributors = new Label
        {
            Text = strings.T("ui.kimi") + Environment.NewLine + strings.T("ui.codex"),
            AutoSize = true,
            Margin = new Padding(0, 0, 0, 0)
        };

        var devsPanel = new FlowLayoutPanel
        {
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            AutoSize = true,
            Dock = DockStyle.Top,
            Padding = new Padding(0, 14, 0, 0)
        };
        devsPanel.Controls.AddRange(new Control[] { devs, emailLink, contributors });

        var okButton = new Button
        {
            Text = "OK",
            DialogResult = DialogResult.OK,
            Width = 90,
            Height = 30,
            FlatStyle = FlatStyle.Flat,
            BackColor = UiTheme.Accent,
            ForeColor = UiTheme.AccentInk
        };
        okButton.FlatAppearance.BorderColor = UiTheme.Border;

        var buttonPanel = new FlowLayoutPanel
        {
            FlowDirection = FlowDirection.RightToLeft,
            Dock = DockStyle.Bottom,
            Height = 40,
            Padding = new Padding(0, 0, 0, 0)
        };
        buttonPanel.Controls.Add(okButton);

        // Порядок добавления важен: Top-панели стекаются сверху вниз,
        // Bottom-панель добавляется последней, чтобы занять низ.
        var content = new Panel { Dock = DockStyle.Fill, Padding = new Padding(24, 20, 24, 10), BackColor = UiTheme.Back };
        content.Controls.Add(buttonPanel);
        content.Controls.Add(devsPanel);
        content.Controls.Add(desc);
        content.Controls.Add(versionLabel);
        content.Controls.Add(title);
        Controls.Add(content);

        AcceptButton = okButton;
        CancelButton = okButton;
        Shown += (_, _) => UiTheme.ApplyBackdrop(this);
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (!disposing) return;
        _windowIcon?.Dispose();
        _bodyFont?.Dispose();
        _titleFont?.Dispose();
        _versionFont?.Dispose();
        _latinFont?.Dispose();
    }
}
