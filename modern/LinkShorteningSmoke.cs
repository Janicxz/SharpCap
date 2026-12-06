using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;

namespace SharpCap;

internal static class LinkShorteningSmoke
{
    private static readonly Uri Original = new("https://images.example.invalid/capture.png?share=fixture");
    private const string Endpoint = "https://shortener.example.invalid/shorten";

    internal static async Task RunAsync()
    {
        string temporary = Path.Combine(Path.GetTempPath(), $"SharpCap-upload-settings-{Guid.NewGuid():N}");
        try
        {
            string path = Path.Combine(temporary, "endpoint.txt");
            UploadPreferences.Save(path, Endpoint);
            if (UploadPreferences.Load(path) != Endpoint || File.ReadAllText(path) != Endpoint)
                throw new InvalidDataException("A clean endpoint did not persist.");
            File.WriteAllText(path, Endpoint + "?token=private");
            if (UploadPreferences.Load(path) is not null)
                throw new InvalidDataException("An endpoint with credentials in the query was loaded.");
            UploadPreferences.Save(path, null);
            if (File.Exists(path)) throw new InvalidDataException("The saved endpoint did not clear.");
        }
        finally
        {
            if (Directory.Exists(temporary)) Directory.Delete(temporary, recursive: true);
        }

        var shortened = await LinkShortening.TryShortenAsync(Endpoint, Original, CancellationToken.None,
            new Stub(HttpStatusCode.OK, """{"url":"https://s.example.invalid/one"}"""));
        if (shortened?.AbsoluteUri != "https://s.example.invalid/one")
            throw new InvalidDataException("A verified short link was not returned.");
        var failure = await LinkShortening.TryShortenAsync(Endpoint, Original, CancellationToken.None,
            new Stub(HttpStatusCode.TemporaryRedirect, """{"url":"https://s.example.invalid/one"}"""));
        if (failure is not null)
            throw new InvalidDataException("A shortener redirect must not replace the original link.");
        var invalid = await LinkShortening.TryShortenAsync(Endpoint, Original, CancellationToken.None,
            new Stub(HttpStatusCode.OK, """{"url":"http://s.example.invalid/one"}"""));
        if (invalid is not null)
            throw new InvalidDataException("A non-HTTPS result must not replace the original link.");
    }

    private sealed class Stub(HttpStatusCode status, string body) : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            if (request.RequestUri?.AbsoluteUri != Endpoint || request.Method != HttpMethod.Post ||
                request.Headers.Authorization is not null || request.Content is null)
                throw new InvalidDataException("The shortener request used the wrong endpoint, method or headers.");
            using JsonDocument doc = JsonDocument.Parse(await request.Content.ReadAsStringAsync(token).ConfigureAwait(false));
            if (doc.RootElement.GetProperty("url").GetString() != Original.AbsoluteUri)
                throw new InvalidDataException("The shortener request did not contain exactly the expected link.");
            return new(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
        }
    }
}
