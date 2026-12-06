using System.Drawing.Imaging;

namespace SharpCap;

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
