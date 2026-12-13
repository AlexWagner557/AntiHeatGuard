using System.Text.Json;

namespace SysTempControl.Tests;

public sealed class SettingsTransferTests
{
    [Fact]
    public async Task ExportImportRoundTripPreservesSettingsAndNormalizesProfiles()
    {
        var directory = Path.Combine(Path.GetTempPath(), "AntiHeatGuardTests", Guid.NewGuid().ToString("N"));
        var path = Path.Combine(directory, "settings.json");
        Directory.CreateDirectory(directory);
        try
        {
            var source = new AppSettings
            {
                Mode = "TrayAndWidget",
                WidgetStyle = "CompactHorizontal",
                Language = "en",
                ActiveProfile = ProfileLibrary.Aggressive
            };
            SettingsNormalization.Apply(source);
            await SettingsTransfer.ExportAsync(source, path);
            var imported = await SettingsTransfer.ImportAsync(path);

            Assert.Equal("TrayAndWidget", imported.Mode);
            Assert.Equal("CompactHorizontal", imported.WidgetStyle);
            Assert.Equal("en", imported.Language);
            Assert.Equal(ProfileLibrary.Aggressive, imported.ActiveProfile);
            Assert.Equal(3, imported.Profiles.Count);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task ImportRejectsBrokenJsonWithoutChangingSettings()
    {
        var path = Path.GetTempFileName();
        try
        {
            await File.WriteAllTextAsync(path, "{broken");
            await Assert.ThrowsAsync<JsonException>(() => SettingsTransfer.ImportAsync(path));
        }
        finally
        {
            File.Delete(path);
        }
    }
}
