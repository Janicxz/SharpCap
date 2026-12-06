using System.Runtime.InteropServices;

namespace SharpCap;

internal sealed class CaptureForm : Form
{
    private readonly PictureBox preview = new() { Dock = DockStyle.Fill, SizeMode = PictureBoxSizeMode.Zoom,
        BackColor = Color.FromArgb(38, 38, 38), AccessibleName = "Capture preview" };
    private readonly ToolStripStatusLabel status = new("Ready. Captures stay on this PC.");
    private readonly Button screen = new() { Text = "Capture screen", AutoSize = true };
    private readonly Button region = new() { Text = "Capture region", AutoSize = true };
    private readonly Button paste = new() { Text = "Paste image", AutoSize = true };
    private readonly Button copy = new() { Text = "Copy image", AutoSize = true, Enabled = false };
    private readonly Button save = new() { Text = "Save PNG…", AutoSize = true, Enabled = false };
    private readonly ContextMenuStrip? trayMenu;
    private readonly NotifyIcon? tray;
    private bool capturing;

    public CaptureForm(bool enableTray = true)
    {
        Text = "SharpCap";
        MinimumSize = new Size(520, 360);
        ClientSize = new Size(840, 550);
        StartPosition = FormStartPosition.CenterScreen;
        AutoScaleMode = AutoScaleMode.Dpi;

        var buttons = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Padding = new Padding(6), WrapContents = true };
        buttons.Controls.AddRange([screen, region, paste, copy, save]);
        var bar = new StatusStrip();
        bar.Items.Add(status);
        Controls.Add(preview);
        Controls.Add(buttons);
        Controls.Add(bar);

        screen.Click += async (_, _) => await CaptureAsync(selectRegion: false);
        region.Click += async (_, _) => await CaptureAsync(selectRegion: true);
        paste.Click += (_, _) => PasteImage();
        copy.Click += (_, _) => CopyImage();
        save.Click += (_, _) => SaveImage();

        if (enableTray)
        {
            var minimize = new Button { Text = "Minimize to tray", AutoSize = true };
            buttons.Controls.Add(minimize);
            minimize.Click += (_, _) => WindowState = FormWindowState.Minimized;
            trayMenu = new ContextMenuStrip();
            trayMenu.Items.Add("Open SharpCap", null, (_, _) => ShowWindow());
            trayMenu.Items.Add("Capture screen", null, async (_, _) => await CaptureAsync(selectRegion: false));
            trayMenu.Items.Add("Capture region", null, async (_, _) => await CaptureAsync(selectRegion: true));
            trayMenu.Items.Add(new ToolStripSeparator());
            trayMenu.Items.Add("Exit", null, (_, _) => Close());
            tray = new NotifyIcon { Text = "SharpCap", Icon = SystemIcons.Application, ContextMenuStrip = trayMenu };
            tray.DoubleClick += (_, _) => ShowWindow();
            Shown += (_, _) => tray.Visible = true;
            Resize += (_, _) => { if (WindowState == FormWindowState.Minimized) Hide(); };
        }
    }

    private void ShowWindow()
    {
        if (capturing) return;
        WindowState = FormWindowState.Normal;
        Show();
        Activate();
    }

    private async Task CaptureAsync(bool selectRegion)
    {
        if (capturing || IsDisposed) return;
        capturing = true;
        Hide();
        try
        {
            // Let the main window (or the tray menu) leave the compositor before copying pixels.
            await Task.Delay(180);
            if (IsDisposed) return;

            var primary = Screen.PrimaryScreen ?? throw new InvalidOperationException("No primary display is available.");
            using Bitmap capture = CaptureImage.PrimaryScreen(primary.Bounds);
            if (selectRegion)
            {
                using var overlay = new RegionPicker(capture, primary.Bounds);
                if (overlay.ShowDialog() == DialogResult.OK)
                    SetPreview(CaptureImage.Crop(capture, overlay.Selection));
                else
                    status.Text = "Region capture cancelled.";
            }
            else
            {
                SetPreview(new Bitmap(capture));
            }
        }
        catch (Exception ex)
        {
            if (!IsDisposed) status.Text = $"Capture failed: {ex.Message}";
        }
        finally
        {
            capturing = false;
            if (!IsDisposed) ShowWindow();
        }
    }

    internal void SetPreview(Bitmap bitmap)
    {
        var previous = preview.Image;
        preview.Image = bitmap;
        previous?.Dispose();
        copy.Enabled = save.Enabled = true;
        status.Text = $"Ready: {bitmap.Width} × {bitmap.Height} pixels.";
    }

    private void PasteImage()
    {
        try
        {
            using Image? fromClipboard = Clipboard.GetImage();
            if (fromClipboard is null)
                status.Text = "The clipboard does not contain an image.";
            else
                SetPreview(new Bitmap(fromClipboard));
        }
        catch (ExternalException)
        {
            status.Text = "The clipboard is busy or unavailable. Try again.";
        }
    }

    private void CopyImage()
    {
        if (preview.Image is not Image image) return;
        try
        {
            Clipboard.SetImage(image);
            status.Text = "Image copied to the clipboard.";
        }
        catch (ExternalException)
        {
            status.Text = "The clipboard is busy or unavailable. Try again.";
        }
    }

    private void SaveImage()
    {
        if (preview.Image is not Image image) return;
        using var dialog = new SaveFileDialog { Filter = "PNG image (*.png)|*.png", DefaultExt = "png",
            AddExtension = true, FileName = $"SharpCap-{DateTime.Now:yyyyMMdd-HHmmss}.png" };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        try
        {
            CaptureImage.SavePng(image, dialog.FileName);
            status.Text = $"Saved {Path.GetFileName(dialog.FileName)}.";
        }
        catch (Exception ex)
        {
            status.Text = $"Save failed: {ex.Message}";
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            if (tray is not null) tray.Visible = false;
            tray?.Dispose();
            trayMenu?.Dispose();
            var ownImage = preview.Image;
            preview.Image = null;
            ownImage?.Dispose();
        }
        base.Dispose(disposing);
    }
}
