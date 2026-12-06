using System.Buffers.Binary;
using System.Drawing.Imaging;

namespace SharpCap;

internal static class ImageImportSmoke
{
    internal static void Run()
    {
        string directory = Path.Combine(Path.GetTempPath(), $"SharpCap import ü 日本語 {Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        try
        {
            string png = Path.Combine(directory, "näyttö 転送 01.png");
            string jpg = Path.Combine(directory, "näyttö 転送 02.JPEG");
            var expected = new Size(31, 23);
            using (var original = new Bitmap(expected.Width, expected.Height, PixelFormat.Format24bppRgb))
            {
                using (var graphics = Graphics.FromImage(original))
                    graphics.Clear(Color.FromArgb(21, 107, 195));
                original.Save(png, ImageFormat.Png);
                original.Save(jpg, ImageFormat.Jpeg);
            }

            using (Bitmap result = ImageImport.Open(png))
            {
                Check(result.Size == expected && result.GetPixel(6, 8).ToArgb() == Color.FromArgb(21, 107, 195).ToArgb(),
                    "PNG dimensions or pixels changed.");
                string renamed = Path.Combine(directory, "moved.png");
                File.Move(png, renamed);
                File.Move(renamed, png);
                Check(result.GetPixel(6, 8).B == 195, "The PNG bitmap did not outlive the source stream.");
            }
            using (Bitmap result = ImageImport.Open(jpg))
            {
                Color pixel = result.GetPixel(6, 8);
                Check(result.Size == expected && Math.Abs(pixel.R - 21) <= 5 && Math.Abs(pixel.G - 107) <= 5 &&
                    Math.Abs(pixel.B - 195) <= 5, "JPEG dimensions or colors changed.");
            }

            string wrong = Path.Combine(directory, "jpeg-masquerading-as.png");
            File.Copy(jpg, wrong);
            ExpectRejection(wrong, "not a valid");
            ExpectRejection(Path.Combine(directory, "missing.png"), "no longer exists");
            ExpectRejection(Path.Combine(directory, "unsupported.bmp"), "Choose a PNG or JPEG");

            string broken = Path.Combine(directory, "broken.png");
            File.WriteAllBytes(broken, [137, 80, 78, 71, 13, 10, 26, 10]);
            ExpectRejection(broken, "not a valid");

            string oversizedPng = Path.Combine(directory, "oversized dimensions.png");
            byte[] oversizedHeader = File.ReadAllBytes(png);
            BinaryPrimitives.WriteInt32BigEndian(oversizedHeader.AsSpan(16, 4), 17_000);
            File.WriteAllBytes(oversizedPng, oversizedHeader);
            ExpectRejection(oversizedPng, "too large");

            string oversizedJpeg = Path.Combine(directory, "oversized dimensions.jpg");
            File.WriteAllBytes(oversizedJpeg, [0xff, 0xd8, 0xff, 0xc0, 0, 7, 8, 0xff, 0xff, 0xff, 0xff]);
            ExpectRejection(oversizedJpeg, "too large");

            string oversizedFile = Path.Combine(directory, "oversized bytes.png");
            using (var file = File.Create(oversizedFile))
                file.SetLength(ImageImport.MaxFileBytes + 1);
            ExpectRejection(oversizedFile, "larger than");
            ExpectRejection(@"\\test.invalid\share\do-not-contact.png", "local drive");

            string output = Path.Combine(directory, "quick output");
            Directory.CreateDirectory(output);
            string prefs = Path.Combine(directory, "quick.json");
            QuickCaptureSettings.Save(prefs, new QuickCaptureOptions(SavePng: true, Folder: output));
            using var form = new CaptureForm(enableTray: false, captureSettingsPath: prefs);
            Check(form.TryImportImage(png), "The form rejected a valid image.");
            var preview = form.Controls.Find("CapturePreview", true).OfType<PictureBox>().Single();
            Image? first = preview.Image;
            Check(first?.Size == expected && !form.TryImportImage(broken) && ReferenceEquals(preview.Image, first),
                "A failed import changed the previous preview.");

            var drop = new DataObject(DataFormats.FileDrop, new[] { jpg });
            Check(form.TryImportDroppedImage(drop), "The form rejected a valid FileDrop.");
            var multi = new DataObject(DataFormats.FileDrop, new[] { png, jpg });
            Check(!form.TryImportDroppedImage(multi) && Directory.GetFiles(output).Length == 0,
                "A multi-drop was accepted or an imported image triggered quick save.");
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    private static void ExpectRejection(string path, string message)
    {
        try
        {
            using var decoded = ImageImport.Open(path);
            throw new InvalidOperationException("The importer accepted a disallowed or malformed input.");
        }
        catch (InvalidDataException ex)
        {
            Check(ex.Message.Contains(message, StringComparison.OrdinalIgnoreCase), $"Unexpected import failure: {ex.Message}");
        }
    }

    private static void Check(bool condition, string message)
    {
        if (!condition)
            throw new InvalidDataException(message);
    }
}
