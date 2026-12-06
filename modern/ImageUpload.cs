using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json;

namespace SharpCap;

internal interface IImageUploader : IDisposable
{
    // The caller must not change the PNG data before completion. Cancellation throws.
    Task<UploadResult> UploadAsync(ReadOnlyMemory<byte> png, CancellationToken cancellationToken);
}

internal enum UploadFailure
{
    None,
    InvalidImage,
    TooLarge,
    RedirectRefused,
    AuthenticationRejected,
    ServerRejected,
    NetworkError,
    TimedOut,
    InvalidResponse
}

internal sealed record UploadResult(Uri? ShareUrl, UploadFailure Failure);

// Wire contract for a user-selected endpoint: POST multipart/form-data with the PNG
// as field "file"; on success, return JSON containing one HTTPS "url" string.
// This adapter deliberately does not choose, store, or enable an endpoint.
internal sealed class CustomHttpsUploader : IImageUploader
{
    internal const int MaximumImageBytes = 32 * 1024 * 1024;
    internal const int MaximumResponseBytes = 16 * 1024;
    private static ReadOnlySpan<byte> PngSignature => [137, 80, 78, 71, 13, 10, 26, 10];
    private readonly Uri endpoint;
    private readonly string? bearerToken;
    private readonly HttpClient client;
    private readonly TimeSpan requestTimeout;

    internal CustomHttpsUploader(string endpoint, string? bearerToken = null)
        : this(endpoint, bearerToken, null, TimeSpan.FromSeconds(30)) { }

    // Test seam. The uploader owns the supplied handler.
    internal CustomHttpsUploader(string endpoint, string? bearerToken, HttpMessageHandler? handler, TimeSpan requestTimeout)
    {
        if (!TryHttpsUri(endpoint, out Uri? address) || address is null ||
            address.Fragment.Length != 0 || address.Query.Length != 0)
            throw new ArgumentException("Enter an absolute HTTPS endpoint without credentials, a fragment or query parameters.", nameof(endpoint));

        if (!string.IsNullOrEmpty(bearerToken) && !IsBearerToken(bearerToken))
            throw new ArgumentException("The Bearer token is not in the expected format.", nameof(bearerToken));

        this.endpoint = address;
        this.bearerToken = string.IsNullOrEmpty(bearerToken) ? null : bearerToken;
        this.requestTimeout = requestTimeout;
        client = new HttpClient(handler ?? new SocketsHttpHandler
        {
            AllowAutoRedirect = false,
            UseCookies = false,
            ConnectTimeout = TimeSpan.FromSeconds(10),
            MaxResponseHeadersLength = 16
        }) { Timeout = Timeout.InfiniteTimeSpan };
    }

    public async Task<UploadResult> UploadAsync(ReadOnlyMemory<byte> png, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (png.Length > MaximumImageBytes) return Failed(UploadFailure.TooLarge);
        if (!png.Span.StartsWith(PngSignature)) return Failed(UploadFailure.InvalidImage);

        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(requestTimeout);
        using var request = new HttpRequestMessage(HttpMethod.Post, endpoint);
        if (bearerToken is not null)
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearerToken);
        request.Headers.Accept.ParseAdd("application/json");

        var form = new MultipartFormDataContent();
        request.Content = form;
        var file = new ReadOnlyMemoryContent(png);
        file.Headers.ContentType = new MediaTypeHeaderValue("image/png");
        form.Add(file, "file", "capture.png");

        try
        {
            using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, limit.Token)
                .ConfigureAwait(false);
            if ((int)response.StatusCode is >= 300 and <= 399) return Failed(UploadFailure.RedirectRefused);
            if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
                return Failed(UploadFailure.AuthenticationRejected);
            if (!response.IsSuccessStatusCode) return Failed(UploadFailure.ServerRejected);

            Uri? shareUrl = await ReadShareUrlAsync(response.Content, bearerToken, limit.Token).ConfigureAwait(false);
            return shareUrl is null ? Failed(UploadFailure.InvalidResponse) : new(shareUrl, UploadFailure.None);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return Failed(UploadFailure.TimedOut);
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return Failed(limit.IsCancellationRequested ? UploadFailure.TimedOut : UploadFailure.NetworkError);
        }
    }

    internal static async Task<Uri?> ReadShareUrlAsync(HttpContent content, string? bearerToken, CancellationToken cancellationToken)
    {
        string? mediaType = content.Headers.ContentType?.MediaType;
        if (mediaType is null || (!mediaType.Equals("application/json", StringComparison.OrdinalIgnoreCase) &&
            !mediaType.EndsWith("+json", StringComparison.OrdinalIgnoreCase)) ||
            content.Headers.ContentLength > MaximumResponseBytes)
            return null;

        var bytes = new byte[MaximumResponseBytes + 1];
        await using Stream input = await content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        int length = await input.ReadAtLeastAsync(bytes.AsMemory(), bytes.Length, false, cancellationToken)
            .ConfigureAwait(false);
        if (length > MaximumResponseBytes) return null;

        try
        {
            using var json = JsonDocument.Parse(bytes.AsMemory(0, length), new JsonDocumentOptions { MaxDepth = 8 });
            if (json.RootElement.ValueKind != JsonValueKind.Object) return null;
            Uri? shareUrl = null;
            bool found = false;
            foreach (var member in json.RootElement.EnumerateObject())
            {
                if (!member.NameEquals("url")) continue;
                if (found || member.Value.ValueKind != JsonValueKind.String ||
                    !TryHttpsUri(member.Value.GetString(), out shareUrl))
                    return null;
                found = true;
            }

            // Do not hand a reflected authentication token to the UI/clipboard.
            if (shareUrl is not null && bearerToken is not null &&
                (shareUrl.OriginalString.Contains(bearerToken, StringComparison.Ordinal) ||
                 Uri.UnescapeDataString(shareUrl.AbsoluteUri).Contains(bearerToken, StringComparison.Ordinal)))
                return null;
            return shareUrl;
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or UriFormatException)
        {
            return null;
        }
    }

    internal static bool TryHttpsUri(string? value, out Uri? uri)
    {
        uri = null;
        if (value is null || value.Length > 4096 || value.Any(c => char.IsControl(c) || char.IsWhiteSpace(c) || c == '\\') ||
            !value.StartsWith("https://", StringComparison.OrdinalIgnoreCase) ||
            !Uri.TryCreate(value, UriKind.Absolute, out Uri? candidate) ||
            candidate.Scheme != Uri.UriSchemeHttps || candidate.UserInfo.Length != 0 ||
            candidate.HostNameType is not (UriHostNameType.Dns or UriHostNameType.IPv4 or UriHostNameType.IPv6))
            return false;
        ReadOnlySpan<char> afterScheme = value.AsSpan("https://".Length);
        int suffix = afterScheme.IndexOfAny('/', '?', '#');
        ReadOnlySpan<char> authority = suffix < 0 ? afterScheme : afterScheme[..suffix];
        if (authority.Contains('@')) return false;
        uri = candidate;
        return true;
    }

    private static bool IsBearerToken(string value)
    {
        if (value.Length > 4096) return false;
        ReadOnlySpan<char> data = value.AsSpan().TrimEnd('=');
        foreach (char c in data)
            if (!char.IsAsciiLetterOrDigit(c) && c is not ('-' or '.' or '_' or '~' or '+' or '/'))
                return false;
        return !data.IsEmpty;
    }

    private static UploadResult Failed(UploadFailure outcome) => new(null, outcome);
    public void Dispose() => client.Dispose();
}
