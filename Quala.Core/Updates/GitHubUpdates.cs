// SPDX-License-Identifier: GPL-3.0-or-later
using System.Net;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Quala.Core;

public sealed record QualaRelease(Version Version, Uri Page)
{
    public bool IsNewerThan(Version installed) => Version > installed;
}

public sealed class GitHubUpdates(HttpClient? client = null)
{
    const string Repository = "ejherran/quala";
    static readonly HttpClient Shared = new(new SocketsHttpHandler
    {
        AllowAutoRedirect = false,
        UseCookies = false,
        PooledConnectionLifetime = TimeSpan.FromMinutes(5)
    })
    {
        Timeout = TimeSpan.FromSeconds(8),
        MaxResponseContentBufferSize = 256 * 1024
    };

    sealed record ReleaseData(
        [property: JsonPropertyName("tag_name")] string? Tag,
        [property: JsonPropertyName("prerelease")] bool? Prerelease,
        [property: JsonPropertyName("draft")] bool? Draft);

    // An unavailable or malformed response is not evidence that Quala is up to date.
    public async Task<QualaRelease?> LatestAsync(CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        using var request = new HttpRequestMessage(HttpMethod.Get, $"https://api.github.com/repos/{Repository}/releases/latest");
        request.Headers.UserAgent.ParseAdd("Quala");
        request.Headers.Accept.ParseAdd("application/vnd.github+json");
        try
        {
            using var response = await (client ?? Shared).SendAsync(request, token).ConfigureAwait(false);
            if (response.StatusCode != HttpStatusCode.OK) return null;
            var body = await response.Content.ReadAsByteArrayAsync(token).ConfigureAwait(false);
            var data = JsonSerializer.Deserialize<ReleaseData>(body);
            if (data is not { Draft: false, Prerelease: false, Tag: { } tag }) return null;

            // Only use canonical three-part tags. Never launch a URL supplied by the response.
            string number = tag.StartsWith('v') ? tag[1..] : tag;
            if (!Version.TryParse(number, out var version) || version.Build < 0 ||
                version.Revision >= 0 || number != version.ToString()) return null;
            return new(version, new Uri($"https://github.com/{Repository}/releases/tag/{tag}"));
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested) { return null; }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or IOException) { return null; }
    }
}
