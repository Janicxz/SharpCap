using System.Net;
using System.Net.Http;
using System.Text.Json;

namespace SharpCap;

internal static class UpdateSmoke
{
    internal static void Run()
    {
        const string prefix = "https://github.com/Janicxz/SharpCap/releases/download/build-12/";
        var valid = JsonSerializer.Serialize(new
        {
            tag_name = "build-12",
            draft = false,
            prerelease = false,
            assets = new[] { "SharpCap-Windows-x64.zip", "SHA256SUMS.txt" }
                .Select(name => new { name, browser_download_url = prefix + name, state = "uploaded" }),
        });
        Check(Read(11, valid) is { Status: UpdateStatus.Available, Latest: 12, Page.Host: "github.com" });
        Check(Read(12, valid) is { Status: UpdateStatus.Current, Page: null });
        Check(Read(14, valid) is { Status: UpdateStatus.Current, Page: null });
        Check(Read(null, valid) is { Status: UpdateStatus.LocalBuild, Latest: 12 });
        Check(Read(11, valid.Replace("github.com", "example.invalid")) is { Status: UpdateStatus.Unavailable });
        Check(Read(11, valid.Replace("build-12", "build-not-a-number")) is { Status: UpdateStatus.Unavailable });
        Check(Read(11, valid.Replace("uploaded", "failed")) is { Status: UpdateStatus.Unavailable });
        Check(Read(11, "{") is { Status: UpdateStatus.Unavailable });
        Check(Read(11, valid, HttpStatusCode.Forbidden) is { Status: UpdateStatus.Unavailable });
    }

    private static ReleaseUpdate Read(int? current, string body, HttpStatusCode status = HttpStatusCode.OK)
    {
        using var client = new HttpClient(new Stub(body, status));
        return ReleaseUpdates.CheckAsync(current, CancellationToken.None, client).GetAwaiter().GetResult();
    }

    private static void Check(bool success)
    {
        if (!success) throw new InvalidDataException("Release update parsing test failed.");
    }

    private sealed class Stub(string body, HttpStatusCode status) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            Check(request.RequestUri?.AbsoluteUri == "https://api.github.com/repos/Janicxz/SharpCap/releases/latest" &&
                request.Method == HttpMethod.Get && request.Headers.Authorization is null);
            return Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(body) });
        }
    }
}
