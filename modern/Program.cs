using System.Drawing.Imaging;

namespace SharpCap;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        bool smoke = args is ["--smoke-test"];
        bool desktopSmoke = args is ["--desktop-smoke-test"];
        bool quickSmoke = args is ["--quick-capture-smoke-test"];
        try
        {
            Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            if (smoke)
            {
                Smoke.Run();
                Console.WriteLine("SharpCap smoke: PASS (PNG round trip, crop and WinForms handle)");
                return 0;
            }
            if (desktopSmoke)
            {
                DesktopSmoke.Run();
                Console.WriteLine("SharpCap desktop smoke: PASS (visible fixture captured with CopyFromScreen and verified after PNG round trip)");
                return 0;
            }

            if (quickSmoke)
            {
                QuickCaptureSmoke.Run();
                Console.WriteLine("SharpCap quick capture smoke: PASS (real clipboard, PNG save, settings and failure isolation)");
                return 0;
            }

            Application.Run(new CaptureForm());
            return 0;
        }
        catch (Exception ex) when (smoke || desktopSmoke || quickSmoke)
        {
            Console.Error.WriteLine($"SharpCap {(desktopSmoke ? "desktop smoke" : quickSmoke ? "quick capture smoke" : "smoke")}: FAIL ({ex})");
            return 1;
        }
    }
}

internal static class CaptureImage
{
    public static Bitmap PrimaryScreen(Rectangle bounds)
    {
        var bitmap = new Bitmap(bounds.Width, bounds.Height, PixelFormat.Format24bppRgb);
        try
        {
            using var graphics = Graphics.FromImage(bitmap);
            graphics.CopyFromScreen(bounds.Location, Point.Empty, bounds.Size);
            return bitmap;
        }
        catch
        {
            bitmap.Dispose();
            throw;
        }
    }

    public static Bitmap Crop(Bitmap image, Rectangle selection)
    {
        Rectangle area = Rectangle.Intersect(new Rectangle(Point.Empty, image.Size), selection);
        if (area.Width <= 0 || area.Height <= 0)
            throw new ArgumentOutOfRangeException(nameof(selection), "The selection is outside the captured image.");

        return image.Clone(area, image.PixelFormat);
    }

    public static void SavePng(Image image, string path, bool overwrite = true)
    {
        // Encode next to the destination and replace it only after the PNG is complete.
        string fullPath = Path.GetFullPath(path);
        string temporary = Path.Combine(Path.GetDirectoryName(fullPath)!, $".sharpcap-{Guid.NewGuid():N}.tmp");
        try
        {
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                image.Save(stream, ImageFormat.Png);
            File.Move(temporary, fullPath, overwrite: overwrite);
        }
        finally
        {
            File.Delete(temporary);
        }
    }
}

internal static class Smoke
{
    public static void Run()
    {
        using var sample = new Bitmap(6, 5, PixelFormat.Format24bppRgb);
        using (var graphics = Graphics.FromImage(sample))
            graphics.Clear(Color.Beige);
        sample.SetPixel(2, 1, Color.DeepPink);
        using Bitmap clipped = CaptureImage.Crop(sample, new Rectangle(2, 1, 2, 3));
        if (clipped.Size != new Size(2, 3) || clipped.GetPixel(0, 0).ToArgb() != Color.DeepPink.ToArgb())
            throw new InvalidDataException("Crop dimensions or pixels did not match.");
        using Bitmap edge = CaptureImage.Crop(sample, new Rectangle(-2, -1, 5, 3));
        if (edge.Size != new Size(3, 2) || edge.GetPixel(2, 1).ToArgb() != Color.DeepPink.ToArgb())
            throw new InvalidDataException("A partially outside crop was not clipped to the image.");

        try
        {
            using var invalid = CaptureImage.Crop(sample, new Rectangle(10, 10, 1, 1));
            throw new InvalidDataException("A completely outside crop was accepted.");
        }
        catch (ArgumentOutOfRangeException)
        {
        }

        string path = Path.Combine(Path.GetTempPath(), $"SharpCap-smoke-{Guid.NewGuid():N}.png");
        try
        {
            CaptureImage.SavePng(sample, path);
            CaptureImage.SavePng(clipped, path);
            using var decoded = new Bitmap(path);
            if (decoded.RawFormat.Guid != ImageFormat.Png.Guid || decoded.Size != clipped.Size ||
                decoded.GetPixel(0, 0).ToArgb() != Color.DeepPink.ToArgb())
                throw new InvalidDataException("PNG dimensions, format or pixels did not round-trip.");

            using var form = new CaptureForm(enableTray: false, loadSettings: false);
            form.SetPreview(new Bitmap(decoded));
            if (form.Handle == IntPtr.Zero)
                throw new InvalidOperationException("The native WinForms window handle could not be created.");
        }
        finally
        {
            File.Delete(path);
        }
    }
}
