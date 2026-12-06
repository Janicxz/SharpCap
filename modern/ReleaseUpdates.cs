using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Text.Json;

namespace SharpCap;

internal enum UpdateStatus { Available, Current, LocalBuild, Unavailable }

internal sealed record ReleaseUpdate(UpdateStatus Status, int? Latest, Uri? Page = null);

internal static class ReleaseUpdates
{
    internal static readonly Uri ReleasesPage = new("https://github.com/Janicxz/SharpCap/releases");
    private static readonly Uri LatestApi = new("https://api.github.com/repos/Janicxz/SharpCap/releases/latest");
    private static readonly HttpClient Client = new(new HttpClientHandler
    {
        AllowAutoRedirect = false,
        UseCookies = false,
    }) { Timeout = TimeSpan.FromSeconds(10), MaxResponseContentBufferSize = 128 * 1024 };

    internal static int? ReadCurrentBuild(string path)
    {
        try
        {
            using var reader = File.OpenText(path);
            Span<char> number = stackalloc char[32];
            int count = reader.ReadBlock(number);
            return count < number.Length && ParseNumber(number[..count].Trim()) is int value ? value : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    internal static async Task<ReleaseUpdate> CheckAsync(int? current, CancellationToken token, HttpClient? client = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, LatestApi);
        request.Headers.UserAgent.ParseAdd("SharpCap/1.0");
        request.Headers.Accept.ParseAdd("application/vnd.github+json");
        try
        {
            using var response = await (client ?? Client).SendAsync(request, token).ConfigureAwait(false);
            if (response.StatusCode != HttpStatusCode.OK)
                return new(UpdateStatus.Unavailable, null);

            using var json = JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(token).ConfigureAwait(false), new() { MaxDepth = 16 });
            var value = json.RootElement;
            if (value.ValueKind != JsonValueKind.Object || !value.TryGetProperty("tag_name", out var tagElement) ||
                tagElement.ValueKind != JsonValueKind.String || tagElement.GetString() is not string tag ||
                !tag.StartsWith("build-", StringComparison.Ordinal) || ParseNumber(tag.AsSpan(6)) is not int latest ||
                !value.TryGetProperty("draft", out var draft) || draft.ValueKind != JsonValueKind.False ||
                !value.TryGetProperty("prerelease", out var prerelease) || prerelease.ValueKind != JsonValueKind.False)
                return new(UpdateStatus.Unavailable, null);

            var page = new Uri(ReleasesPage.AbsoluteUri + "/tag/" + tag);
            string prefix = ReleasesPage.AbsoluteUri + "/download/" + tag + "/";
            if (!HasAsset(value, "SharpCap-Windows-x64.zip", prefix) || !HasAsset(value, "SHA256SUMS.txt", prefix))
                return new(UpdateStatus.Unavailable, null);

            return current switch
            {
                null => new(UpdateStatus.LocalBuild, latest, page),
                int n when n < latest => new(UpdateStatus.Available, latest, page),
                _ => new(UpdateStatus.Current, latest),
            };
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or IOException)
        {
            return new(UpdateStatus.Unavailable, null);
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested)
        {
            return new(UpdateStatus.Unavailable, null);
        }
    }

    private static int? ParseNumber(ReadOnlySpan<char> input) =>
        int.TryParse(input, NumberStyles.None, CultureInfo.InvariantCulture, out int n) &&
        n > 0 && input.Length == n.ToString(CultureInfo.InvariantCulture).Length ? n : null;

    private static bool HasAsset(JsonElement release, string name, string prefix) =>
        release.TryGetProperty("assets", out var assets) && assets.ValueKind == JsonValueKind.Array &&
        assets.EnumerateArray().Any(asset => asset.ValueKind == JsonValueKind.Object &&
            asset.TryGetProperty("name", out var n) && n.ValueKind == JsonValueKind.String && n.GetString() == name &&
            asset.TryGetProperty("browser_download_url", out var url) && url.ValueKind == JsonValueKind.String &&
            url.GetString() == prefix + name &&
            asset.TryGetProperty("state", out var state) && state.ValueKind == JsonValueKind.String &&
            state.GetString() == "uploaded");
}
