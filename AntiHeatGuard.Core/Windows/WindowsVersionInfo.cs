using System.Runtime.InteropServices;
using System.Security;
using Microsoft.Win32;

namespace SysTempControl;

/// <summary>Название, выпуск и сборка Windows без WMI и внешних процессов.</summary>
internal sealed record WindowsVersionInfo(string ProductName, string DisplayVersion, string Build)
{
    private const string RegistryPath = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion";

    internal static WindowsVersionInfo Read()
    {
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(RegistryPath);
            var product = key?.GetValue("ProductName") as string ?? RuntimeInformation.OSDescription;
            var display = key?.GetValue("DisplayVersion") as string
                ?? key?.GetValue("ReleaseId") as string ?? "";
            var build = key?.GetValue("CurrentBuildNumber") as string
                ?? key?.GetValue("CurrentBuild") as string
                ?? Environment.OSVersion.Version.Build.ToString();
            if (key?.GetValue("UBR") is int revision) build += $".{revision}";
            return new WindowsVersionInfo(NormalizeProductName(product, build), display, build);
        }
        catch (Exception error) when (error is SecurityException or UnauthorizedAccessException or IOException)
        {
            return new WindowsVersionInfo(RuntimeInformation.OSDescription, "",
                Environment.OSVersion.Version.ToString());
        }
    }

    internal static string NormalizeProductName(string productName, string build)
    {
        // На части Windows 11 значение ProductName по совместимости остаётся Windows 10.
        var prefix = build.Split('.')[0];
        return int.TryParse(prefix, out var number) && number >= 22000
            && productName.StartsWith("Windows 10", StringComparison.OrdinalIgnoreCase)
            ? "Windows 11" + productName["Windows 10".Length..]
            : productName;
    }
}
