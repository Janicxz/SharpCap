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

            var off = QuickCaptureSettings.Load(prefs);
            Check(!off.CopyImage && !off.SavePng && off.Folder is null, "Missing settings must be off.");
            var disabled = QuickCapture.Run(image, off, _ => throw new InvalidOperationException("Unexpected copy."));
            Check(disabled.StatusText() is null && Directory.GetFiles(root).Length == 0, "Disabled actions had side effects.");
            File.WriteAllText(prefs, "{");
            Check(QuickCaptureSettings.Load(prefs) == off, "Corrupt settings must default to off.");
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

            var onlySave = QuickCapture.Run(image, both with { CopyImage = false }, _ => throw new InvalidOperationException("Unexpected copy."));
            Check(!onlySave.Copied && onlySave.SavedPath is not null && onlySave.SavedPath != first.SavedPath &&
                File.Exists(first.SavedPath), "A second save reused the first filename.");

            var busy = QuickCapture.Run(image, both, _ => throw new ExternalException());
            Check(!busy.AllSucceeded && busy.CopyError is not null && !busy.Copied && busy.SavedPath is not null, "Busy clipboard prevented saving.");
            var missing = QuickCapture.Run(image, both with { Folder = Path.Combine(root, "missing") }, Clipboard.SetImage);
            Check(missing.Copied && missing.SavedPath is null && missing.SaveError is not null, "Missing folder was not isolated from copy.");
        }
        finally
        {
            // CI uses an isolated runner; always remove the synthetic clipboard image.
            try { Clipboard.Clear(); }
            finally { Directory.Delete(root, recursive: true); }
        }
    }

    private static void Verify(Bitmap image) =>
        Check(image.Size == new Size(12, 9) && image.GetPixel(3, 5).ToArgb() == Color.LimeGreen.ToArgb() &&
            image.GetPixel(0, 0).ToArgb() == Color.DarkViolet.ToArgb(), "Quick capture changed pixel values.");

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidDataException(message);
    }
}
