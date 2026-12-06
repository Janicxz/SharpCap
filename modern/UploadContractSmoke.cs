using System.Net;
using System.Net.Http;
using System.Text;

namespace SharpCap;

internal static class UploadContractSmoke
{
    private const string Endpoint = "https://uploads.example.invalid/images";
    private const string ExampleToken = "synthetic-token-for-tests";
    private static readonly byte[] Png = Convert.FromBase64String(
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+a0LsAAAAASUVORK5CYII=");

    internal static async Task RunAsync()
    {
        foreach (string value in new[] { "https://", "http://uploads.example.invalid/images", "https://user:pass@example.invalid/",
            "https://@example.invalid/", "https://example.invalid/?token=test", "https://example.invalid/#upload", "https://example.invalid/ white",
            "https://example.invalid\\@unsafe.invalid/", " https://example.invalid/" })
            ExpectInvalid(() => new CustomHttpsUploader(value));

        ExpectInvalid(() => new CustomHttpsUploader(Endpoint, "token\r\nX-Header: test"));

        using (var client = Fake(InspectRequest, ExampleToken))
        {
            UploadResult uploaded = await client.UploadAsync(Png, CancellationToken.None);
            Check(uploaded.Failure == UploadFailure.None && uploaded.ShareUrl?.AbsoluteUri ==
                "https://images.example.invalid/a.png?sig=example", "A valid signed share URL was not returned.");
        }

        await VerifyFailure(UploadFailure.RedirectRefused, HttpStatusCode.TemporaryRedirect,
            "{\"url\":\"https://images.example.invalid/a.png\"}", redirect: new Uri("https://redirect.example.invalid"));
        await VerifyFailure(UploadFailure.AuthenticationRejected, HttpStatusCode.Unauthorized, "secret response");
        await VerifyFailure(UploadFailure.ServerRejected, HttpStatusCode.ServiceUnavailable, "secret response");
        foreach (string invalid in new[]
        {
            "{}", "[]", "{\"url\":42}", "{\"url\":\"https://\"", "{\"url\":\"//images.example.invalid/a.png\"}",
            "{\"url\":\"http://images.example.invalid/a.png\"}", "{\"url\":\"https://user:secret@images.example.invalid/a.png\"}",
            """{"url":"https://images.example.invalid/\uD800"}""",
            "{\"url\":\"javascript:alert(1)\"}", "{\"url\":\"https://images.example.invalid/a.png\",\"url\":\"https://other.invalid/\"}",
            "{\"url\":\"https://images.example.invalid/a.png?token=" + ExampleToken + "\"}",
            "{\"url\":\"https://images.example.invalid/a.png?token=%73ynthetic-token-for-tests\"}"
        })
            await VerifyFailure(UploadFailure.InvalidResponse, HttpStatusCode.OK, invalid, token: ExampleToken);

        await VerifyFailure(UploadFailure.InvalidResponse, HttpStatusCode.OK, "{}", "text/html");
        await VerifyFailure(UploadFailure.InvalidResponse, HttpStatusCode.OK,
            new string(' ', CustomHttpsUploader.MaximumResponseBytes + 1));
        using (var client = Fake((_, _) =>
        {
            var stream = new UnknownLengthStream(Encoding.UTF8.GetBytes(new string(' ', CustomHttpsUploader.MaximumResponseBytes + 1)));
            var content = new StreamContent(stream);
            content.Headers.ContentType = new("application/json");
            Check(!content.Headers.ContentLength.HasValue, "The chunked fixture unexpectedly has a declared size.");
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = content });
        }))
            Assert(await client.UploadAsync(Png, CancellationToken.None), UploadFailure.InvalidResponse);

        using (var client = Fake((_, _) => throw new HttpRequestException("Do not echo server/request details")))
            Assert(await client.UploadAsync(Png, CancellationToken.None), UploadFailure.NetworkError);

        using (var client = Fake((_, _) => throw new InvalidOperationException("Invalid input went to the network.")))
        {
            Assert(await client.UploadAsync(new byte[] {1, 2, 3}, CancellationToken.None), UploadFailure.InvalidImage);
            Assert(await client.UploadAsync(new byte[CustomHttpsUploader.MaximumImageBytes + 1], CancellationToken.None), UploadFailure.TooLarge);
        }

        using (var client = Fake(WaitForever, timeout: TimeSpan.FromMilliseconds(50)))
            Assert(await client.UploadAsync(Png, CancellationToken.None), UploadFailure.TimedOut);

        using (var client = Fake(WaitForever))
        using (var cancel = new CancellationTokenSource(TimeSpan.FromMilliseconds(50)))
        {
            try
            {
                await client.UploadAsync(Png, cancel.Token);
                throw new InvalidOperationException("Caller cancellation was not propagated.");
            }
            catch (OperationCanceledException) when (cancel.IsCancellationRequested) { }
        }
    }

    private static CustomHttpsUploader Fake(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send,
        string? token = null, TimeSpan? timeout = null) =>
        new(Endpoint, token, new FakeHandler(send), timeout ?? TimeSpan.FromSeconds(5));

    private static async Task<HttpResponseMessage> InspectRequest(HttpRequestMessage request, CancellationToken token)
    {
        Check(request.Method == HttpMethod.Post && request.RequestUri?.AbsoluteUri == Endpoint, "Wrong request destination or method.");
        Check(request.Headers.Authorization?.Scheme == "Bearer" && request.Headers.Authorization?.Parameter == ExampleToken,
            "The explicit Bearer token was not sent with this request.");
        Check(request.Content is MultipartFormDataContent, "The body is not multipart.");
        var file = ((MultipartFormDataContent)request.Content!).Single();
        Check(file.Headers.ContentType?.MediaType == "image/png" && file.Headers.ContentDisposition?.Name?.Trim('"') == "file" &&
            file.Headers.ContentDisposition?.FileName?.Trim('"') == "capture.png", "Wrong multipart contract.");
        Check((await file.ReadAsByteArrayAsync(token)).SequenceEqual(Png), "The upload changed the PNG bytes.");
        return Reply(HttpStatusCode.Created, "{\"url\":\"https://images.example.invalid/a.png?sig=example\",\"trace\":\"irrelevant\"}");
    }

    private static async Task<HttpResponseMessage> WaitForever(HttpRequestMessage _, CancellationToken token)
    {
        await Task.Delay(Timeout.InfiniteTimeSpan, token);
        throw new InvalidOperationException("The delay should have been cancelled.");
    }

    private static HttpResponseMessage Reply(HttpStatusCode status, string body, string mediaType = "application/json") =>
        new(status) { Content = new StringContent(body, Encoding.UTF8, mediaType) };

    private static async Task VerifyFailure(UploadFailure failure, HttpStatusCode status, string body,
        string mediaType = "application/json", Uri? redirect = null, string? token = null)
    {
        int calls = 0;
        using var client = Fake((request, _) =>
        {
            calls++;
            Check((request.Headers.Authorization is not null) == (token is not null), "Auth sent without opt-in config.");
            var response = Reply(status, body, mediaType);
            if (redirect is not null) response.Headers.Location = redirect;
            return Task.FromResult(response);
        }, token);
        Assert(await client.UploadAsync(Png, CancellationToken.None), failure);
        Check(calls == 1, "The uploader retried or followed a redirect.");
    }

    private static void Assert(UploadResult result, UploadFailure failure) =>
        Check(result.ShareUrl is null && result.Failure == failure, $"Expected no URL and {failure}, got {result.Failure}.");

    private static void ExpectInvalid(Func<CustomHttpsUploader> create)
    {
        try
        {
            using var invalid = create();
            throw new InvalidOperationException("Unsafe configuration was accepted.");
        }
        catch (ArgumentException) { }
    }

    private static void Check(bool success, string message)
    {
        if (!success) throw new InvalidOperationException(message);
    }

    private sealed class FakeHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            send(request, cancellationToken);
    }

    private sealed class UnknownLengthStream(byte[] data) : MemoryStream(data)
    {
        public override bool CanSeek => false;
    }
}
