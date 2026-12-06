namespace SharpCap;

internal sealed class GalleryWindow : Form
{
    private readonly ListView files = new()
    {
        Name = "GalleryFiles", AccessibleName = "Saved screenshots", Dock = DockStyle.Fill,
        View = View.Details, FullRowSelect = true, MultiSelect = false, HideSelection = false, ShowItemToolTips = true,
    };
    private readonly PictureBox preview = new()
    {
        Name = "GalleryPreview", AccessibleName = "Screenshot preview", Dock = DockStyle.Fill,
        SizeMode = PictureBoxSizeMode.Zoom, BackColor = SystemColors.ControlDarkDark,
    };
    private readonly Label location = new()
    {
        Name = "GalleryFolder", AccessibleName = "Current folder", TextAlign = ContentAlignment.MiddleLeft,
        Dock = DockStyle.Fill, AutoEllipsis = true, Padding = new Padding(4, 0, 4, 0),
    };
    private readonly Label status = new()
    {
        Name = "GalleryStatus", AccessibleName = "Gallery status", Dock = DockStyle.Fill, AutoEllipsis = true,
        TextAlign = ContentAlignment.MiddleLeft,
    };
    private readonly Button open = new() { Name = "GalleryOpen", Text = "Open in SharpCap", AutoSize = true, Enabled = false };
    private readonly CancellationTokenSource lifetime = new();
    private readonly SemaphoreSlim decodeGate = new(1, 1);
    private string? folder, verifiedFolder;
    private int scanId, selectionId;
    private string? readyPath;

    internal string? SelectedPath { get; private set; }

    internal GalleryWindow(string? initialFolder)
    {
        folder = initialFolder;
        Text = "SharpCap Screenshot Gallery";
        AutoScaleDimensions = new SizeF(96, 96);
        AutoScaleMode = AutoScaleMode.Dpi;
        ClientSize = new Size(800, 490);
        MinimumSize = new Size(630, 400);
        StartPosition = FormStartPosition.CenterParent;
        ShowInTaskbar = false;

        var choose = new Button { Text = "Choose folder…", AutoSize = true };
        var refresh = new Button { Text = "Refresh", AutoSize = true };
        choose.Click += async (_, _) =>
        {
            using var dialog = new FolderBrowserDialog { Description = "Choose a local screenshot folder", UseDescriptionForTitle = true };
            if (verifiedFolder is not null) dialog.SelectedPath = verifiedFolder;
            if (dialog.ShowDialog(this) != DialogResult.OK) return;
            folder = dialog.SelectedPath;
            await RefreshAsync();
        };
        refresh.Click += async (_, _) => await RefreshAsync();
        var top = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 1, Margin = Padding.Empty };
        top.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        top.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        top.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        top.Controls.Add(location, 0, 0);
        top.Controls.Add(choose, 1, 0);
        top.Controls.Add(refresh, 2, 0);

        files.Columns.Add("Screenshot", 195);
        files.Columns.Add("Modified", 118);
        files.SelectedIndexChanged += async (_, _) => await PreviewAsync();
        files.ItemActivate += (_, _) => OpenSelection();
        var body = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = Padding.Empty };
        body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 43));
        body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 57));
        body.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        body.Controls.Add(files, 0, 0);
        body.Controls.Add(preview, 1, 0);

        var close = new Button { Text = "Close", AutoSize = true, DialogResult = DialogResult.Cancel };
        CancelButton = close;
        open.Click += (_, _) => OpenSelection();
        var bottom = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 1, Margin = Padding.Empty };
        bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        bottom.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        bottom.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        bottom.Controls.Add(status, 0, 0);
        bottom.Controls.Add(open, 1, 0);
        bottom.Controls.Add(close, 2, 0);

        var frame = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, Padding = new Padding(10) };
        frame.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        frame.RowStyles.Add(new RowStyle(SizeType.Absolute, 36));
        frame.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        frame.RowStyles.Add(new RowStyle(SizeType.Absolute, 36));
        frame.Controls.Add(top, 0, 0);
        frame.Controls.Add(body, 0, 1);
        frame.Controls.Add(bottom, 0, 2);
        Controls.Add(frame);
        Shown += async (_, _) => await RefreshAsync();
    }

    private async Task RefreshAsync()
    {
        int request = ++scanId;
        ++selectionId;
        ReplacePreview(null);
        files.Items.Clear();
        location.Text = folder ?? "No screenshot folder selected";
        if (folder is not { Length: > 0 } path)
        {
            status.Text = "Choose a folder to browse saved screenshots.";
            return;
        }
        status.Text = "Reading this folder…";
        CancellationToken token = lifetime.Token;
        try
        {
            GalleryEntry[] snapshot = await Task.Run(() => ScreenshotGallery.List(path, token), token);
            if (request != scanId || token.IsCancellationRequested) return;
            verifiedFolder = path;
            files.BeginUpdate();
            try
            {
                files.Items.AddRange(snapshot.Select(entry => new ListViewItem([
                    Path.GetFileName(entry.Path), entry.WrittenUtc.ToLocalTime().ToString("g")
                ]) { Tag = entry, ToolTipText = Path.GetFileName(entry.Path) }).ToArray());
            }
            finally { files.EndUpdate(); }
            status.Text = snapshot.Length == 0 ? "No supported images in this folder."
                : snapshot.Length == ScreenshotGallery.Limit ? "Showing up to 300 newest images."
                : $"{snapshot.Length} images. Select one to preview it.";
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception ex) when (ex is InvalidDataException or IOException or UnauthorizedAccessException or ArgumentException or System.Security.SecurityException)
        {
            if (request != scanId || token.IsCancellationRequested) return;
            status.Text = ex is InvalidDataException ? ex.Message : "Could not read the folder. Choose a different one.";
        }
    }

    private async Task PreviewAsync()
    {
        int request = ++selectionId;
        ReplacePreview(null);
        if (files.SelectedItems.Count != 1 || files.SelectedItems[0].Tag is not GalleryEntry entry) return;
        status.Text = "Loading preview…";
        CancellationToken token = lifetime.Token;
        try
        {
            await decodeGate.WaitAsync(token);
            try
            {
                if (request != selectionId) return;
                var decoded = await Task.Run(() =>
                {
                    Bitmap thumbnail = ScreenshotGallery.Thumbnail(entry.Path, out Size size);
                    return (thumbnail, size);
                }, token);
                if (request != selectionId || token.IsCancellationRequested)
                {
                    decoded.thumbnail.Dispose();
                    return;
                }
                ReplacePreview(decoded.thumbnail);
                readyPath = entry.Path;
                open.Enabled = true;
                status.Text = $"{decoded.size.Width} × {decoded.size.Height} • {Path.GetFileName(entry.Path)}";
            }
            finally { decodeGate.Release(); }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception ex) when (ex is InvalidDataException or IOException or UnauthorizedAccessException or ArgumentException or System.Security.SecurityException)
        {
            if (request == selectionId && !token.IsCancellationRequested)
                status.Text = ex is InvalidDataException ? ex.Message : "Could not open this image. It may have moved.";
        }
    }

    private void OpenSelection()
    {
        if (readyPath is null) return;
        SelectedPath = readyPath;
        DialogResult = DialogResult.OK;
    }

    private void ReplacePreview(Bitmap? image)
    {
        Image? old = preview.Image;
        preview.Image = image;
        old?.Dispose();
        open.Enabled = false;
        readyPath = null;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && !IsDisposed)
        {
            lifetime.Cancel();
            ReplacePreview(null);
            lifetime.Dispose();
        }
        base.Dispose(disposing);
    }
}
