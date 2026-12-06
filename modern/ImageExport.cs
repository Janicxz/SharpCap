using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace SharpCap;

internal enum ExportFormat
{
    Png,
    Jpeg,
    Bmp,
    Gif,
    Tiff,
}

internal sealed record ImageExportOptions(ExportFormat Format = ExportFormat.Png, int JpegQuality = 90, bool DropShadow = false)
{
    internal ImageExportOptions Normalized() => this with
    {
        Format = Enum.IsDefined(Format) ? Format : ExportFormat.Png,
        JpegQuality = Math.Clamp(JpegQuality, 1, 100),
    };

    internal string Extension => Format switch
    {
        ExportFormat.Jpeg => "jpg",
        ExportFormat.Bmp => "bmp",
        ExportFormat.Gif => "gif",
        ExportFormat.Tiff => "tif",
        _ => "png",
    };
    internal string Filter => Format switch
    {
        ExportFormat.Jpeg => "JPEG image (*.jpg;*.jpeg)|*.jpg;*.jpeg",
        ExportFormat.Bmp => "Bitmap image (*.bmp)|*.bmp",
        ExportFormat.Gif => "GIF image (*.gif)|*.gif",
        ExportFormat.Tiff => "TIFF image (*.tif;*.tiff)|*.tif;*.tiff",
        _ => "PNG image (*.png)|*.png",
    };

    internal bool AcceptsPath(string path)
    {
        var ext = Path.GetExtension(path);
        return (Format switch
        {
            ExportFormat.Jpeg => new[] { ".jpg", ".jpeg" },
            ExportFormat.Tiff => new[] { ".tif", ".tiff" },
            _ => new[] { "." + Extension },
        }).Contains(ext, StringComparer.OrdinalIgnoreCase);
    }
}

internal static class ImageExport
{
    internal const int ShadowPadding = 12;

    internal static Bitmap? Save(Image image, string path, ImageExportOptions options, bool overwrite, bool prepareClipboard = false)
    {
        options = options.Normalized();
        if (!options.AcceptsPath(path))
            throw new ArgumentException($"Save with the .{options.Extension} extension for the selected format.", nameof(path));

        string fullPath = Path.GetFullPath(path);
        string temporary = Path.Combine(Path.GetDirectoryName(fullPath)!, $".sharpcap-{Guid.NewGuid():N}.tmp");
        bool temporaryCreated = false;
        Bitmap? clipboardImage = null;
        try
        {
            using (var stream = new FileStream(temporary, FileMode.CreateNew,
                prepareClipboard ? FileAccess.ReadWrite : FileAccess.Write, FileShare.None))
            {
                temporaryCreated = true;
                Write(image, stream, options);
                if (prepareClipboard)
                {
                    // Decode our own encoded output without reopening an arbitrary Gallery path.
                    // Copy only after the final file is committed successfully.
                    stream.Position = 0;
                    try
                    {
                        using var decoded = Image.FromStream(stream, useEmbeddedColorManagement: true, validateImageData: true);
                        clipboardImage = new Bitmap(decoded);
                    }
                    catch (Exception ex) when (ex is ArgumentException or ExternalException or IOException or OutOfMemoryException)
                    {
                        // Preparing the clipboard must not prevent a successful save.
                    }
                }
            }
            File.Move(temporary, fullPath, overwrite: overwrite);
            temporaryCreated = false;
            return clipboardImage;
        }
        catch
        {
            clipboardImage?.Dispose();
            throw;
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
        // retains the source pixels regardless of the export options.
        bool opaque = options.Format is ExportFormat.Jpeg or ExportFormat.Bmp;
        using Bitmap? rendered = options.DropShadow || opaque
            ? Render(image, options.DropShadow, opaque)
            : null;
        Image output = rendered ?? image;

        if (options.Format != ExportFormat.Jpeg)
        {
            ImageFormat format = options.Format switch
            {
                ExportFormat.Bmp => ImageFormat.Bmp,
                ExportFormat.Gif => ImageFormat.Gif,
                ExportFormat.Tiff => ImageFormat.Tiff,
                _ => ImageFormat.Png,
            };
            output.Save(stream, format);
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
