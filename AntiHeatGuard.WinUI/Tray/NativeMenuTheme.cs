using System.Runtime.InteropServices;

namespace AntiHeatGuard.WinUI;

/// <summary>Включает системную тему для нативных Win32-меню в Windows 11.</summary>
internal static class NativeMenuTheme
{
    internal static void ApplySystem()
    {
        // PreferredAppMode.AllowDark: приложение следует системной теме Windows.
        SetPreferredAppMode(1);
        FlushMenuThemes();
    }

    [DllImport("uxtheme.dll", EntryPoint = "#135")]
    private static extern int SetPreferredAppMode(int appMode);

    [DllImport("uxtheme.dll", EntryPoint = "#136")]
    private static extern void FlushMenuThemes();
}
