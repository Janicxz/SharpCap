using System.Drawing.Imaging;

namespace SharpCap;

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

        VerifyCaptureWorkflow(sample);
        HotkeySmoke.Run();
        DesktopRegionSmoke.Verify();
        ImageImportSmoke.Run();
        FeedbackSmoke.Run();
        Task.Run(UploadContractSmoke.RunAsync).GetAwaiter().GetResult();
        Task.Run(LinkShorteningSmoke.RunAsync).GetAwaiter().GetResult();
        UpdateSmoke.Run();
        StartupSmoke.Run();
        Task.Run(ImageHandoffSmoke.Run).GetAwaiter().GetResult();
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

    private static void VerifyCaptureWorkflow(Bitmap sample)
    {
        var negativeDisplay = new Rectangle(-1920, -180, sample.Width, sample.Height);
        int captures = 0;
        var workflow = new CaptureWorkflow(bounds =>
        {
            if (bounds != negativeDisplay)
                throw new InvalidDataException("Display coordinates were changed before acquisition.");
            captures++;
            return sample.Clone(new Rectangle(Point.Empty, sample.Size), sample.PixelFormat);
        });

        using Bitmap full = workflow.AcquireScreen(negativeDisplay);
        if (full.Size != sample.Size || full.GetPixel(2, 1).ToArgb() != Color.DeepPink.ToArgb())
            throw new InvalidDataException("The whole frame changed in the workflow.");

        using Bitmap? region = workflow.AcquireRegion(negativeDisplay, frame =>
        {
            if (frame.GetPixel(2, 1).ToArgb() != Color.DeepPink.ToArgb())
                throw new InvalidDataException("The picker did not receive the acquired frame.");
            return new Rectangle(2, 1, 2, 3);
        });
        if (region is null || region.Size != new Size(2, 3) || region.GetPixel(0, 0).ToArgb() != Color.DeepPink.ToArgb())
            throw new InvalidDataException("The cropped frame changed or did not outlive the picker.");

        using Bitmap? cancelled = workflow.AcquireRegion(negativeDisplay, _ => null);
        if (cancelled is not null || captures != 3)
            throw new InvalidDataException("Cancelling the picker must return no output.");
    }
}
