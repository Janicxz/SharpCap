using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace SharpCap;

internal enum ExportFormat
{
    Png,
    Jpeg
}

internal sealed record ImageExportOptions(ExportFormat Format = ExportFormat.Png, int JpegQuality = 90, bool DropShadow = false)
{
    internal ImageExportOptions Normalized() => this with
    {
        Format = Format == ExportFormat.Jpeg ? ExportFormat.Jpeg : ExportFormat.Png,
        JpegQuality = Math.Clamp(JpegQuality, 1, 100),
    };

    internal string Extension => Format == ExportFormat.Jpeg ? "jpg" : "png";
    internal string Filter => Format == ExportFormat.Jpeg ? "JPEG image (*.jpg;*.jpeg)|*.jpg;*.jpeg" : "PNG image (*.png)|*.png";

    internal bool AcceptsPath(string path)
    {
        var extension = Path.GetExtension(path);
        return Format == ExportFormat.Jpeg
            ? extension.Equals(".jpg", StringComparison.OrdinalIgnoreCase) || extension.Equals(".jpeg", StringComparison.OrdinalIgnoreCase)
            : extension.Equals(".png", StringComparison.OrdinalIgnoreCase);
    }
}

internal static class ImageExport
{
    internal const int ShadowPadding = 12;

    internal static void Save(Image image, string path, ImageExportOptions options, bool overwrite)
    {
        options = options.Normalized();
        if (!options.AcceptsPath(path))
            throw new ArgumentException($"Save with the .{options.Extension} extension for the selected format.", nameof(path));

        string fullPath = Path.GetFullPath(path);
        string temporary = Path.Combine(Path.GetDirectoryName(fullPath)!, $".sharpcap-{Guid.NewGuid():N}.tmp");
        bool temporaryCreated = false;
        try
        {
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                temporaryCreated = true;
                Write(image, stream, options);
            }
            File.Move(temporary, fullPath, overwrite: overwrite);
        }
        finally
        {
            if (temporaryCreated)
                File.Delete(temporary);
        }
    }

    private static void Write(Image image, Stream stream, ImageExportOptions options)
    {
        // If a transform is needed, render it onto a disposable copy. The preview
        // and clipboard retain the source pixels regardless of the export options.
        using Bitmap? rendered = options.DropShadow || options.Format == ExportFormat.Jpeg
            ? Render(image, options.DropShadow, options.Format == ExportFormat.Jpeg)
            : null;
        Image output = rendered ?? image;

        if (options.Format == ExportFormat.Png)
        {
            output.Save(stream, ImageFormat.Png);
            return;
        }

        ImageCodecInfo jpeg = ImageCodecInfo.GetImageEncoders().First(
            encoder => encoder.FormatID == ImageFormat.Jpeg.Guid);
        using var parameters = new EncoderParameters(1);
        parameters.Param[0] = new EncoderParameter(Encoder.Quality, (long)options.JpegQuality);
        output.Save(stream, jpeg, parameters);
    }

    private static Bitmap Render(Image image, bool shadow, bool opaque)
    {
        int pad = shadow ? ShadowPadding : 0;
        var output = new Bitmap(checked(image.Width + 2 * pad), checked(image.Height + 2 * pad),
            opaque ? PixelFormat.Format24bppRgb : PixelFormat.Format32bppArgb);
        try
        {
            using var graphics = Graphics.FromImage(output);
            graphics.Clear(opaque ? Color.White : Color.Transparent);
            if (shadow)
            {
                graphics.SmoothingMode = SmoothingMode.AntiAlias;
                var area = new Rectangle(pad + 3, pad + 4, image.Width, image.Height);
                for (int spread = 7; spread >= 0; spread--)
                {
                    var expanded = Rectangle.Inflate(area, spread, spread);
                    using var brush = new SolidBrush(Color.FromArgb(8 + (7 - spread) * 4, 0, 0, 0));
                    graphics.FillRoundedRectangle(brush, expanded, new Size(Math.Min(8, expanded.Width), Math.Min(8, expanded.Height)));
                }
            }

            graphics.DrawImageUnscaled(image, pad, pad);
            return output;
        }
        catch
        {
            output.Dispose();
            throw;
        }
    }
}
