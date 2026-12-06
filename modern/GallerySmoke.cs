using System.Runtime.InteropServices;

namespace SharpCap;

internal static class GallerySmoke
{
    internal static void Verify()
    {
        string folder = Path.Combine(Path.GetTempPath(), $"SharpCap-gallery-{Guid.NewGuid():N}");
        Directory.CreateDirectory(folder);
        try
        {
            using var source = new Bitmap(24, 16);
            using (var graphics = Graphics.FromImage(source)) graphics.Clear(Color.DarkOrange);
            var formats = new[] { ExportFormat.Png, ExportFormat.Jpeg, ExportFormat.Bmp, ExportFormat.Gif, ExportFormat.Tiff };
            for (int i = 0; i < formats.Length; i++)
            {
                var export = new ImageExportOptions(Format: formats[i]);
                string path = Path.Combine(folder, $"capture {i}.{export.Extension}");
                ImageExport.Save(source, path, export, overwrite: false);
                File.SetLastWriteTimeUtc(path, new DateTime(2025, 1, 1, 0, i, 0, DateTimeKind.Utc));
                using (Bitmap thumbnail = ScreenshotGallery.Thumbnail(path, out Size actual))
                    Check(actual == source.Size && thumbnail.Size == source.Size, $"Could not preview {formats[i]}.");
                string rename = path + ".tmp";
                File.Move(path, rename);
                File.Move(rename, path);
            }

            Directory.CreateDirectory(Path.Combine(folder, "nested"));
            File.WriteAllText(Path.Combine(folder, "notes.txt"), "not an image");
            File.WriteAllText(Path.Combine(folder, "nested", "ignored.png"), "not an image");
            GalleryEntry[] files = ScreenshotGallery.List(folder, CancellationToken.None);
            Check(files.Length == formats.Length && Path.GetFileName(files[0].Path).StartsWith("capture 4."),
                "Gallery ordering, extension filter, or non-recursive scan failed.");
            try
            {
                ScreenshotGallery.List(@"\\fixture.invalid\does-not-exist", CancellationToken.None);
                throw new InvalidOperationException("The gallery accepted a remote folder.");
            }
            catch (InvalidDataException) { }

            string bad = Path.Combine(folder, "invalid.bmp");
            File.WriteAllText(bad, "not a bitmap");
            try
            {
                using var unexpected = ScreenshotGallery.Open(bad);
                throw new InvalidOperationException("The gallery accepted a malformed image.");
            }
            catch (InvalidDataException) { }

            using var dialog = new GalleryWindow(folder);
            bool verified = false;
            using var inspect = new System.Windows.Forms.Timer { Interval = 50 };
            int attempts = 0;
            inspect.Tick += (_, _) =>
            {
                try
                {
                    if (++attempts >= 100) { dialog.DialogResult = DialogResult.Cancel; return; }
                    var list = dialog.Controls.Find("GalleryFiles", true).OfType<ListView>().Single();
                    if (list.Items.Count == 0) return;
                    if (list.SelectedItems.Count == 0)
                    {
                        var newest = list.Items.Cast<ListViewItem>().Single(item =>
                            item.Tag is GalleryEntry entry && entry.Path == files[0].Path);
                        newest.Selected = true;
                        newest.Focused = true;
                        list.Select();
                        return;
                    }
                    var preview = dialog.Controls.Find("GalleryPreview", true).OfType<PictureBox>().Single();
                    var open = dialog.Controls.Find("GalleryOpen", true).OfType<Button>().Single();
                    if (preview.Image is null || !open.Enabled) return;
                    verified = list.Visible && preview.Visible && preview.Image.Size == source.Size;
                    if (verified) open.PerformClick();
                }
                catch (Exception ex) when (ex is InvalidOperationException or ExternalException)
                {
                    dialog.DialogResult = DialogResult.Cancel;
                }
            };
            inspect.Start();
            DialogResult result = dialog.ShowDialog();
            Check(verified && result == DialogResult.OK && dialog.SelectedPath == files[0].Path,
                "The gallery did not list, preview and open a saved image.");
        }
        finally { Directory.Delete(folder, recursive: true); }
    }

    private static void Check(bool success, string message)
    {
        if (!success) throw new InvalidDataException(message);
    }
}
