using Microsoft.UI.Composition;
using Microsoft.UI.Composition.SystemBackdrops;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using SysTempControl;
using Windows.UI;
using Windows.UI.ViewManagement;

namespace AntiHeatGuard.WinUI;

/// <summary>Создаёт системный акрил; специальный режим не меняет акцент при потере фокуса.</summary>
internal static class AcrylicAppearance
{
    internal static SystemBackdrop CreateBackdrop(AppSettings settings) => settings.UiAccentOnly
        ? new AccentOnlyBackdrop(AccentColor(settings.UiAccent))
        : new DesktopAcrylicBackdrop();

    internal static Color AccentColor(string? hex) => TryParseColor(hex, out var color)
        ? color
        : new UISettings().GetColorValue(UIColorType.Accent);

    internal static bool TryParseColor(string? hex, out Color color)
    {
        color = default;
        if (string.IsNullOrEmpty(hex) || hex.Length != 7 || !hex.StartsWith('#')
            || !int.TryParse(hex[1..], System.Globalization.NumberStyles.HexNumber,
                System.Globalization.CultureInfo.InvariantCulture, out var rgb)) return false;
        color = Color.FromArgb(255, (byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);
        return true;
    }

    private sealed class AccentOnlyBackdrop(Color accent) : SystemBackdrop
    {
        private DesktopAcrylicController? _controller;
        private SystemBackdropConfiguration? _configuration;

        protected override void OnTargetConnected(
            ICompositionSupportsSystemBackdrop connectedTarget, XamlRoot xamlRoot)
        {
            base.OnTargetConnected(connectedTarget, xamlRoot);
            if (_controller is not null)
                throw new InvalidOperationException("Этот акриловый фон нельзя назначать двум окнам.");

            _controller = new DesktopAcrylicController
            {
                Kind = DesktopAcrylicKind.Base,
                TintColor = accent,
                FallbackColor = accent,
                TintOpacity = 0.32f,
                LuminosityOpacity = 0f
            };
            _configuration = GetDefaultSystemBackdropConfiguration(connectedTarget, xamlRoot);
            _configuration.IsInputActive = true;
            _controller.SetSystemBackdropConfiguration(_configuration);
            _controller.AddSystemBackdropTarget(connectedTarget);
        }

        protected override void OnDefaultSystemBackdropConfigurationChanged(
            ICompositionSupportsSystemBackdrop target, XamlRoot xamlRoot)
        {
            base.OnDefaultSystemBackdropConfigurationChanged(target, xamlRoot);
            if (_configuration is null || _controller is null) return;
            _configuration.IsInputActive = true;
            // После смены фокуса контроллер получает конфигурацию заново и не ослабляет акцент.
            _controller.SetSystemBackdropConfiguration(_configuration);
        }

        protected override void OnTargetDisconnected(ICompositionSupportsSystemBackdrop disconnectedTarget)
        {
            if (_controller is not null)
            {
                _controller.RemoveSystemBackdropTarget(disconnectedTarget);
                _controller.Dispose();
                _controller = null;
            }
            _configuration = null;
            base.OnTargetDisconnected(disconnectedTarget);
        }
    }
}
