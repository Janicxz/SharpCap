using System.Net.Http;
using System.Net.Http.Json;

namespace SharpCap;

internal static class LinkShortening
{
    internal static async Task<Uri?> TryShortenAsync(
        string endpoint, Uri original, CancellationToken cancellationToken, HttpMessageHandler? testHandler = null)
    {
        if (!CustomHttpsUploader.TryHttpsUri(endpoint, out Uri? address) || address is null ||
            address.Fragment.Length != 0 || address.Query.Length != 0)
            throw new ArgumentException("Enter a direct HTTPS endpoint without credentials, a fragment or query.");
        if (!CustomHttpsUploader.TryHttpsUri(original.AbsoluteUri, out _))
            throw new ArgumentException("Only a valid HTTPS share link can be sent for shortening.");

        using var client = new HttpClient(testHandler ?? new SocketsHttpHandler
        {
            AllowAutoRedirect = false,
            UseCookies = false,
            ConnectTimeout = TimeSpan.FromSeconds(7),
            MaxResponseHeadersLength = 16,
        })
        {
            Timeout = TimeSpan.FromSeconds(15),
            MaxResponseContentBufferSize = CustomHttpsUploader.MaximumResponseBytes,
        };
        using var request = new HttpRequestMessage(HttpMethod.Post, address);
        request.Headers.Accept.ParseAdd("application/json");
        request.Content = JsonContent.Create(new { url = original.AbsoluteUri });
        try
        {
            using var response = await client.SendAsync(request, cancellationToken).ConfigureAwait(false);
            return response.IsSuccessStatusCode
                ? await CustomHttpsUploader.ReadShareUrlAsync(response.Content, null, cancellationToken).ConfigureAwait(false)
                : null;
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return null;
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return null;
        }
    }
}

internal sealed class ShortenerDialog : Form
{
    private readonly TextBox endpoint = new() { Dock = DockStyle.Top, AccessibleName = "HTTPS shortener endpoint" };
    private readonly Label status = new() { Dock = DockStyle.Bottom, AutoSize = true, Text = "The endpoint receives the entire share link." };
    private readonly Button shorten = new() { Text = "Send link", AutoSize = true };
    private readonly Button cancel = new() { Text = "Cancel", AutoSize = true, DialogResult = DialogResult.Cancel };
    private readonly Uri original;
    private CancellationTokenSource? active;

    internal Uri? ShortLink { get; private set; }

    internal ShortenerDialog(Uri original)
    {
        this.original = original;
        Text = "Optional link shortening";
        AutoScaleMode = AutoScaleMode.Dpi;
        ClientSize = new Size(480, 128);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterParent;
        Padding = new Padding(12);
        MaximizeBox = MinimizeBox = ShowInTaskbar = false;

        var buttons = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, FlowDirection = FlowDirection.RightToLeft };
        buttons.Controls.AddRange([cancel, shorten]);
        Controls.Add(status);
        Controls.Add(buttons);
        Controls.Add(endpoint);
        Controls.Add(new Label { Text = "Compatible HTTPS shortener endpoint:", Dock = DockStyle.Top, AutoSize = true });
        AcceptButton = shorten;
        CancelButton = cancel;
        shorten.Click += async (_, _) => await TryShorten();
    }

    private async Task TryShorten()
    {
        if (active is not null) return;
        using var token = new CancellationTokenSource();
        active = token;
        shorten.Enabled = endpoint.Enabled = false;
        status.Text = "Sending the link to your configured shortener…";
        try
        {
            ShortLink = await LinkShortening.TryShortenAsync(endpoint.Text.Trim(), original, token.Token);
            if (IsDisposed) return;
            if (ShortLink is not null) DialogResult = DialogResult.OK;
            else status.Text = "No short link received. The original link is unchanged.";
        }
        catch (ArgumentException ex)
        {
            if (!IsDisposed) status.Text = ex.Message;
        }
        catch (OperationCanceledException) { }
        finally
        {
            active = null;
            if (!IsDisposed) shorten.Enabled = endpoint.Enabled = true;
        }
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (DialogResult != DialogResult.OK)
        {
            active?.Cancel();
            ShortLink = null;
        }
        base.OnFormClosing(e);
    }
}
