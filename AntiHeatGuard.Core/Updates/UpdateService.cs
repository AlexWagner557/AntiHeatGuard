using System.Net.Http.Headers;
using System.Text.Json;

namespace SysTempControl;

internal sealed record UpdateRelease(Version Version, string Tag, string Title, string Url);

internal interface IUpdateService
{
    Task<UpdateRelease> GetLatestAsync(CancellationToken cancellationToken = default);
}

/// <summary>Получает метаданные последнего релиза; ничего не скачивает и не устанавливает.</summary>
internal sealed class UpdateService : IUpdateService
{
    internal const string LatestReleaseUrl =
        "https://api.github.com/repos/AlexWagner557/AntiHeatGuard/releases/latest";

    private static readonly HttpClient Client = CreateClient();

    public async Task<UpdateRelease> GetLatestAsync(CancellationToken cancellationToken = default)
    {
        using var response = await Client.GetAsync(LatestReleaseUrl, cancellationToken).ConfigureAwait(false);
        _ = response.EnsureSuccessStatusCode();
        var json = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        return ParseRelease(json);
    }

    internal static UpdateRelease ParseRelease(string json)
    {
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        var tag = root.GetProperty("tag_name").GetString() ?? "";
        var url = root.GetProperty("html_url").GetString() ?? "";
        var title = root.TryGetProperty("name", out var name) ? name.GetString() ?? tag : tag;
        if (!TryParseVersion(tag, out var version))
            throw new FormatException($"GitHub вернул неподдерживаемый номер версии: {tag}");
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri)
            || uri.Scheme != Uri.UriSchemeHttps || !uri.Host.Equals("github.com", StringComparison.OrdinalIgnoreCase))
            throw new FormatException("GitHub вернул некорректную ссылку на релиз.");
        return new UpdateRelease(version, tag, title, url);
    }

    internal static bool IsNewer(Version release, Version current) => release > current;

    private static bool TryParseVersion(string tag, out Version version)
    {
        var value = tag.Trim().TrimStart('v', 'V');
        var suffix = value.IndexOfAny(['-', '+']);
        if (suffix >= 0) value = value[..suffix];
        return Version.TryParse(value, out version!);
    }

    private static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(12) };
        client.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("AntiHeatGuard", typeof(UpdateService).Assembly.GetName().Version!.ToString(3)));
        client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        return client;
    }
}
