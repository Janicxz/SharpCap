using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace SharpCap;

internal static class QuickCaptureSmoke
{
    internal static void Run()
    {
        // This explicitly invoked CI test uses the Windows clipboard, not an ordinary run.
        string root = Path.Combine(Path.GetTempPath(), $"SharpCap-quick-smoke-{Guid.NewGuid():N}");
        Directory.CreateDirectory(root);
        try
        {
            using var image = new Bitmap(12, 9, PixelFormat.Format24bppRgb);
            using (var graphics = Graphics.FromImage(image)) graphics.Clear(Color.DarkViolet);
            image.SetPixel(3, 5, Color.LimeGreen);
            string prefs = Path.Combine(root, "prefs.json");

            var defaults = QuickCaptureSettings.Load(prefs);
            Check(!defaults.CopyImage && defaults.SavePng && defaults.CopySavedImage && defaults.Folder is null,
                "Missing settings must save automatically and copy the exported image.");
            var off = defaults with { SavePng = false };
            var disabled = QuickCapture.Run(image, off, _ => throw new InvalidOperationException("Unexpected copy."));
            Check(disabled.StatusText() is null && Directory.GetFiles(root).Length == 0, "Disabled actions had side effects.");
            File.WriteAllText(prefs, "{");
            Check(QuickCaptureSettings.Load(prefs) == off, "Corrupt settings must not enable automatic output.");
            File.WriteAllText(prefs, """{"CopyImage":true,"SavePng":true}""");
            var legacy = QuickCaptureSettings.Load(prefs);
            Check(legacy.CopyImage && legacy.SavePng && legacy.CopySavedImage && legacy.Output.Format == ExportFormat.Png,
                "Pre-format settings did not preserve quick saving as PNG.");
            File.WriteAllText(prefs, """{"SavePng":false,"CopySavedImage":false,"Folder":"custom"}""");
            var optedOut = QuickCaptureSettings.Load(prefs);
            Check(!optedOut.SavePng && !optedOut.CopySavedImage && optedOut.Folder == "custom",
                "Existing opt-outs and the selected folder must be preserved.");
            string defaultFolder = Path.Combine(root, "Pictures", "SharpCap");
            var idle = QuickCapture.Run(image, off, _ => throw new InvalidOperationException("Unexpected copy."), defaultFolder);
            Check(idle.SavedPath is null && !Directory.Exists(defaultFolder), "Disabled saving created the default folder.");
            var defaultSave = QuickCapture.Run(image, defaults, Clipboard.SetImage, defaultFolder);
            Check(defaultSave.AllSucceeded && defaultSave.Copied && defaultSave.SavedPath is not null &&
                Path.GetDirectoryName(defaultSave.SavedPath) == defaultFolder && File.Exists(defaultSave.SavedPath),
                "First capture did not save to the default folder and copy the image.");
            using (var clipboard = Clipboard.GetImage())
            {
                Check(clipboard is not null, "Default capture left no image on the Windows clipboard.");
                using var bitmap = new Bitmap(clipboard!);
                Verify(bitmap);
            }
            var notices = new List<FeedbackNotice>();
            new CaptureFeedback().Record(CaptureFeedback.FromQuickActions(defaultSave),
                FeedbackOptions.Load(Path.Combine(root, "feedback.json")), notices.Add);
            Check(notices is [{ Text: "Image saved and copied to the clipboard.", Warning: false }],
                "Default capture did not request its Windows notification.");

            Check(QuickCapture.Run(image, off with { SavePng = true, Folder = Path.Combine(root, "missing-custom") },
                _ => throw new InvalidOperationException("Unexpected copy."), defaultFolder).SavedPath is null,
                "A missing explicit folder silently fell back to the default.");

            var both = new QuickCaptureOptions(true, true, root);
            QuickCaptureSettings.Save(prefs, both);
            Check(QuickCaptureSettings.Load(prefs) == both, "Preferences did not round-trip.");

            var first = QuickCapture.Run(image, both, Clipboard.SetImage);
            Check(first.AllSucceeded && first.Copied && first.SavedPath is not null, "Both quick actions did not succeed.");
            using (var clipboard = Clipboard.GetImage())
            {
                Check(clipboard is not null, "Windows clipboard did not return an image.");
                using var bitmap = new Bitmap(clipboard!);
                Verify(bitmap);
            }
            using (var saved = new Bitmap(first.SavedPath!))
            {
                Check(saved.RawFormat.Guid == ImageFormat.Png.Guid, "Quick save was not a PNG.");
                Verify(saved);
            }

            var onlySave = QuickCapture.Run(image, both with { CopyImage = false, CopySavedImage = false }, _ => throw new InvalidOperationException("Unexpected copy."));
            Check(!onlySave.Copied && onlySave.SavedPath is not null && onlySave.SavedPath != first.SavedPath &&
                File.Exists(first.SavedPath), "A second save reused the first filename.");

            var busy = QuickCapture.Run(image, both, _ => throw new ExternalException());
            Check(!busy.AllSucceeded && busy.CopyError is not null && !busy.Copied && busy.SavedPath is not null, "Busy clipboard prevented saving.");
            var failedSaveFolder = Path.Combine(root, "missing");
            var noCopyAfterFailure = QuickCapture.Run(image, both with { CopyImage = false, Folder = failedSaveFolder },
                _ => throw new InvalidOperationException("A failed save triggered a clipboard write."));
            Check(!noCopyAfterFailure.Copied && noCopyAfterFailure.SaveError is not null, "A failed save was reported as copied.");
            var missing = QuickCapture.Run(image, both with { Folder = failedSaveFolder }, Clipboard.SetImage);
            Check(missing.Copied && missing.SavedPath is null && missing.SaveError is not null, "Missing folder was not isolated from copy.");
            VerifyExport(root, prefs, image, both);
            VerifyRasterFormats(root, image);
        }
        finally
        {
            // CI uses an isolated runner; always remove the synthetic clipboard image.
            try { Clipboard.Clear(); }
            finally { Directory.Delete(root, recursive: true); }
        }
    }

    private static void VerifyExport(string root, string prefs, Bitmap fixture, QuickCaptureOptions baseline)
    {
        var jpeg = new ImageExportOptions(ExportFormat.Jpeg, JpegQuality: 85, DropShadow: true);
        var configured = baseline with { Export = jpeg };
        QuickCaptureSettings.Save(prefs, configured);
        Check(QuickCaptureSettings.Load(prefs) == configured, "Export options did not round-trip.");

        var savedJpeg = QuickCapture.Run(fixture, configured with { CopyImage = false }, image =>
        {
            int pad = ImageExport.ShadowPadding;
            Check(image.Size == new Size(fixture.Width + 2 * pad, fixture.Height + 2 * pad),
                "Clipboard received the unexported capture instead of the saved image.");
            using var savedCopy = new Bitmap(image);
            Color matte = savedCopy.GetPixel(0, 0);
            Check(matte.R > 220 && matte.G > 220 && matte.B > 220, "The clipboard missed the JPEG matte.");
        });
        Check(savedJpeg.AllSucceeded && savedJpeg.SavedPath?.EndsWith(".jpg", StringComparison.Ordinal) == true,
            "The JPEG quick save did not use the correct extension.");
        using (var decoded = new Bitmap(savedJpeg.SavedPath!))
        {
            Check(decoded.RawFormat.Guid == ImageFormat.Jpeg.Guid && decoded.Width == fixture.Width + 2 * ImageExport.ShadowPadding
                && decoded.Height == fixture.Height + 2 * ImageExport.ShadowPadding, "JPEG format or shadow dimensions were wrong.");
            Color background = decoded.GetPixel(0, 0);
            Check(background.R > 220 && background.G > 220 && background.B > 220, "JPEG matte was not light.");
        }
        Verify(fixture);

        string shadowPath = Path.Combine(root, "shadow.png");
        ImageExport.Save(fixture, shadowPath, new(DropShadow: true), overwrite: false);
        byte[] original = File.ReadAllBytes(shadowPath);
        try
        {
            ImageExport.Save(fixture, shadowPath, new(), overwrite: false);
            throw new InvalidDataException("A non-overwriting save replaced an existing file.");
        }
        catch (IOException)
        {
            Check(File.ReadAllBytes(shadowPath).SequenceEqual(original), "The existing PNG changed after a collision.");
        }
        using (var shadowed = new Bitmap(shadowPath))
        {
            int pad = ImageExport.ShadowPadding;
            Check(shadowed.RawFormat.Guid == ImageFormat.Png.Guid && shadowed.GetPixel(0, 0).A == 0,
                "The shadow PNG did not preserve a transparent background.");
            Check(shadowed.GetPixel(10, pad + 5).A is > 0 and < 255, "The PNG had no translucent shadow.");
            Check(shadowed.GetPixel(pad + 3, pad + 5).ToArgb() == Color.LimeGreen.ToArgb(),
                "The shadow altered the pixels of the underlying capture.");
        }

        using var chart = new Bitmap(96, 64, PixelFormat.Format24bppRgb);
        var random = new Random(4);
        for (int y = 0; y < chart.Height; y++)
        for (int x = 0; x < chart.Width; x++)
            chart.SetPixel(x, y, Color.FromArgb(random.Next(256), random.Next(256), random.Next(256)));
        string lowPath = Path.Combine(root, "low.jpg");
        string highPath = Path.Combine(root, "high.jpeg");
        ImageExport.Save(chart, lowPath, new(ExportFormat.Jpeg, JpegQuality: 10), overwrite: false);
        ImageExport.Save(chart, highPath, new(ExportFormat.Jpeg, JpegQuality: 95), overwrite: false);
        using var low = new Bitmap(lowPath);
        using var high = new Bitmap(highPath);
        Check(low.RawFormat.Guid == ImageFormat.Jpeg.Guid && high.RawFormat.Guid == ImageFormat.Jpeg.Guid
            && low.Size == chart.Size && high.Size == chart.Size, "Non-shadow JPEG round-trip changed the format or dimensions.");
        Check(new FileInfo(highPath).Length > new FileInfo(lowPath).Length, "The JPEG quality setting had no effect.");
    }

    private static void VerifyRasterFormats(string root, Bitmap fixture)
    {
        var expected = new[] { (ExportFormat.Bmp, ImageFormat.Bmp), (ExportFormat.Gif, ImageFormat.Gif),
            (ExportFormat.Tiff, ImageFormat.Tiff) };
        foreach (var (format, imageFormat) in expected)
        {
            var options = new ImageExportOptions(format);
            var outcome = QuickCapture.Run(fixture, new QuickCaptureOptions(false, true, root, options), _ => { });
            Check(outcome.SavedPath is not null && outcome.SaveError is null, $"{format} did not save.");
            using var decoded = new Bitmap(outcome.SavedPath!);
            Check(decoded.RawFormat.Guid == imageFormat.Guid && decoded.Size == fixture.Size,
                $"{format} did not decode as the selected format or dimensions changed.");
            Check(options.AcceptsPath(outcome.SavedPath!), $"{format} wrote the wrong extension.");
        }
        Check(new ImageExportOptions(ExportFormat.Tiff).AcceptsPath("screenshot.TIFF"), "Missing TIFF alias.");
    }

    private static void Verify(Bitmap image) =>
        Check(image.Size == new Size(12, 9) && image.GetPixel(3, 5).ToArgb() == Color.LimeGreen.ToArgb() &&
            image.GetPixel(0, 0).ToArgb() == Color.DarkViolet.ToArgb(), "Quick capture changed pixel values.");

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidDataException(message);
    }
}
