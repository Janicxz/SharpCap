using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace SharpCap;

internal sealed class UploadDialog : Form
{
    private readonly TextBox endpoint = new() { Dock = DockStyle.Fill, AccessibleName = "HTTPS upload endpoint" };
    private readonly CheckBox remember = new() { Text = "Remember this endpoint (not the token)", AutoSize = true };
    private readonly TextBox token = new() { Dock = DockStyle.Fill, UseSystemPasswordChar = true, AccessibleName = "Optional Bearer token" };
    private readonly TextBox link = new() { Dock = DockStyle.Fill, ReadOnly = true, AccessibleName = "Returned share link" };
    private readonly Label status = new() { Dock = DockStyle.Fill, AutoEllipsis = true, Text = "Nothing is sent until you click Upload." };
    private readonly Button upload = new() { Text = "Upload", AutoSize = true };
    private readonly Button copy = new() { Text = "Copy link", AutoSize = true, Enabled = false };
    private readonly Button shorten = new() { Text = "Shorten link…", AutoSize = true, Enabled = false };
    private readonly Button close = new() { Text = "Close", AutoSize = true };
    private readonly Bitmap snapshot;
    private readonly Action<CaptureOutcome> report;
    private CancellationTokenSource? active;
    private bool closeAfterCancellation;

    internal UploadDialog(Image image, Action<CaptureOutcome> report)
    {
        snapshot = new Bitmap(image);
        this.report = report;
        endpoint.Text = UploadPreferences.Load(UploadPreferences.DefaultPath) ?? "";
        remember.Checked = endpoint.Text.Length > 0;
        Text = "Upload image to your server";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        AutoScaleMode = AutoScaleMode.Dpi;
        ClientSize = new Size(540, 256);
        StartPosition = FormStartPosition.CenterParent;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;

        var table = new TableLayoutPanel { ColumnCount = 2, RowCount = 7, Dock = DockStyle.Fill, Padding = new Padding(12) };
        table.ColumnStyles.Add(new(SizeType.AutoSize));
        table.ColumnStyles.Add(new(SizeType.Percent, 100));
        for (int i = 0; i < 5; i++) table.RowStyles.Add(new(SizeType.AutoSize));
        table.RowStyles.Add(new(SizeType.Percent, 100));
        table.RowStyles.Add(new(SizeType.AutoSize));
        var intro = new Label
        {
            AutoSize = true, Margin = new Padding(3, 0, 3, 12),
            Text = "Use an HTTPS endpoint you control. The token is not saved."
        };
        table.Controls.Add(intro, 0, 0);
        table.SetColumnSpan(intro, 2);
        AddField(table, 1, "Endpoint", endpoint);
        AddField(table, 2, "Bearer token (optional)", token);
        AddField(table, 3, "Share link", link);
        table.Controls.Add(remember, 0, 4);
        table.SetColumnSpan(remember, 2);
        table.Controls.Add(status, 0, 5);
        table.SetColumnSpan(status, 2);

        var actions = new FlowLayoutPanel { FlowDirection = FlowDirection.RightToLeft, Dock = DockStyle.Fill, AutoSize = true };
        actions.Controls.AddRange([close, copy, shorten, upload]);
        table.Controls.Add(actions, 0, 6);
        table.SetColumnSpan(actions, 2);
        Controls.Add(table);
        AcceptButton = upload;
        CancelButton = close;
        close.Click += (_, _) => Close();
        copy.Click += (_, _) => CopyLink();
        shorten.Click += (_, _) => ShortenLink();
        upload.Click += async (_, _) => await UploadAsync();
    }

    private static void AddField(TableLayoutPanel table, int row, string label, Control field)
    {
        table.Controls.Add(new Label { Text = label, AutoSize = true, Anchor = AnchorStyles.Left }, 0, row);
        table.Controls.Add(field, 1, row);
    }

    private async Task UploadAsync()
    {
        if (active is not null) return;
        IImageUploader provider;
        try
        {
            provider = new CustomHttpsUploader(endpoint.Text.Trim(), token.Text);
        }
        catch (ArgumentException ex)
        {
            status.Text = ex.Message.Split(" (Parameter", StringSplitOptions.None)[0];
            return;
        }

        using (provider)
        using (var cancellation = new CancellationTokenSource())
        {
            active = cancellation;
            SetBusy(true);
            link.Clear();
            copy.Enabled = shorten.Enabled = false;
            string settingsNotice = "";
            try { UploadPreferences.Save(UploadPreferences.DefaultPath, remember.Checked ? endpoint.Text.Trim() : null); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { settingsNotice = " Endpoint preference could not be saved."; }
            status.Text = "Encoding and sending the preview…" + settingsNotice;
            try
            {
                var png = await Task.Run(EncodePreview, cancellation.Token);
                cancellation.Token.ThrowIfCancellationRequested();
                var result = await provider.UploadAsync(png, cancellation.Token);
                if (result.ShareUrl is not null)
                {
                    link.Text = result.ShareUrl.AbsoluteUri;
                    copy.Enabled = shorten.Enabled = true;
                    status.Text = "Upload succeeded. Use Copy link to share it." + settingsNotice;
                    report(CaptureOutcome.UploadCompleted);
                }
                else
                {
                    status.Text = MessageFor(result.Failure) + settingsNotice;
                    report(CaptureOutcome.UploadFailed);
                }
            }
            catch (OperationCanceledException)
            {
                status.Text = "Upload cancelled in SharpCap. The server may already have received the file.";
                report(CaptureOutcome.UploadCancelled);
            }
            catch (Exception ex) when (ex is IOException or ExternalException or InvalidOperationException)
            {
                status.Text = "Could not encode the preview. The image was not sent.";
                report(CaptureOutcome.UploadFailed);
            }
            finally
            {
                active = null;
                SetBusy(false);
                token.Clear();
                if (closeAfterCancellation) Close();
            }
        }
    }

    private byte[] EncodePreview()
    {
        using var buffer = new MemoryStream();
        snapshot.Save(buffer, ImageFormat.Png);
        return buffer.ToArray();
    }

    private static string MessageFor(UploadFailure error) => error switch
    {
        UploadFailure.TooLarge => "The PNG is larger than 32 MiB.",
        UploadFailure.InvalidImage => "SharpCap could not prepare a PNG.",
        UploadFailure.RedirectRefused => "The server redirected the upload. Enter its direct HTTPS endpoint.",
        UploadFailure.AuthenticationRejected => "The server rejected the credentials.",
        UploadFailure.InvalidResponse => "The server did not return a valid HTTPS share link.",
        UploadFailure.TimedOut => "Upload timed out. Check the server before retrying.",
        UploadFailure.ServerRejected => "The server rejected the upload.",
        _ => "Could not reach the upload endpoint.",
    };

    private void ShortenLink()
    {
        if (!Uri.TryCreate(link.Text, UriKind.Absolute, out var current)) return;
        using var dialog = new ShortenerDialog(current);
        if (dialog.ShowDialog(this) == DialogResult.OK && dialog.ShortLink is { } result)
        {
            link.Text = result.AbsoluteUri;
            status.Text = "Short link ready. Use Copy link to share it.";
        }
    }

    private void CopyLink()
    {
        try
        {
            Clipboard.SetText(link.Text);
            status.Text = "Share link copied.";
            report(CaptureOutcome.ShareLinkCopied);
        }
        catch (ExternalException)
        {
            status.Text = "Clipboard busy. Try Copy link again.";
        }
    }

    private void SetBusy(bool busy)
    {
        endpoint.Enabled = remember.Enabled = !busy;
        token.Enabled = !busy;
        upload.Enabled = !busy;
        close.Text = busy ? "Cancel and close" : "Close";
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (active is not null)
        {
            closeAfterCancellation = true;
            active.Cancel();
            e.Cancel = true;
        }
        base.OnFormClosing(e);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) snapshot.Dispose();
        base.Dispose(disposing);
    }
}
