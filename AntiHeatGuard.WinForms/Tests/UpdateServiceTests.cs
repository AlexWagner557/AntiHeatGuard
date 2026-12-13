namespace SysTempControl.Tests;

public sealed class UpdateServiceTests
{
    [Fact]
    public void ParsesLatestGithubRelease()
    {
        var release = UpdateService.ParseRelease("""
            {
              "tag_name": "v3.1.0",
              "name": "Anti Heat Guard 3.1.0",
              "html_url": "https://github.com/AlexWagner557/AntiHeatGuard/releases/tag/v3.1.0"
            }
            """);

        Assert.Equal(new Version(3, 1, 0), release.Version);
        Assert.Equal("v3.1.0", release.Tag);
        Assert.Equal("Anti Heat Guard 3.1.0", release.Title);
        Assert.StartsWith("https://github.com/", release.Url);
    }

    [Theory]
    [InlineData("v3.2.0-beta.1", 3, 2, 0)]
    [InlineData("3.1.1+build.5", 3, 1, 1)]
    public void ParsesReleaseSuffixes(string tag, int major, int minor, int build)
    {
        var release = UpdateService.ParseRelease($"{{\"tag_name\":\"{tag}\",\"html_url\":\"https://github.com/AlexWagner557/AntiHeatGuard/releases/tag/{tag}\"}}");
        Assert.Equal(new Version(major, minor, build), release.Version);
    }

    [Theory]
    [InlineData("{\"tag_name\":\"latest\",\"html_url\":\"https://github.com/AlexWagner557/AntiHeatGuard/releases\"}")]
    [InlineData("{\"tag_name\":\"v3.1.0\",\"html_url\":\"https://example.com/release\"}")]
    public void RejectsInvalidReleaseMetadata(string json) =>
        Assert.Throws<FormatException>(() => UpdateService.ParseRelease(json));

    [Fact]
    public void ComparesReleaseAgainstFourPartAssemblyVersion()
    {
        Assert.True(UpdateService.IsNewer(new Version(3, 1, 1), new Version(3, 1, 0, 0)));
        Assert.False(UpdateService.IsNewer(new Version(3, 1, 0), new Version(3, 1, 0, 0)));
        Assert.False(UpdateService.IsNewer(new Version(3, 0, 1), new Version(3, 1, 0, 0)));
    }
}
