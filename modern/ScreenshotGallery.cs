using System.Buffers.Binary;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace SharpCap;

internal sealed record GalleryEntry(string Path, DateTime WrittenUtc);

internal static class ScreenshotGallery
{
    internal const int Limit = 300;

    internal static GalleryEntry[] List(string folder, CancellationToken token)
    {
        folder = EnsureLocal(folder);
        var latest = new PriorityQueue<GalleryEntry, (DateTime, string)>();
        var options = new EnumerationOptions
        {
            RecurseSubdirectories = false, IgnoreInaccessible = true,
            AttributesToSkip = FileAttributes.ReparsePoint | FileAttributes.Offline | FileAttributes.System | FileAttributes.Hidden
        };
        foreach (var file in new DirectoryInfo(folder).EnumerateFiles("*", options))
        {
            token.ThrowIfCancellationRequested();
            if (Format(file.Extension) is null) continue;
            var entry = new GalleryEntry(file.FullName, file.LastWriteTimeUtc);
            latest.Enqueue(entry, (entry.WrittenUtc, entry.Path));
            if (latest.Count > Limit) latest.Dequeue();
        }
        return latest.UnorderedItems.Select(x => x.Element).OrderByDescending(x => x.WrittenUtc)
            .ThenBy(x => x.Path, StringComparer.OrdinalIgnoreCase).ToArray();
    }

    internal static Bitmap Open(string path)
    {
        path = EnsureLocal(path);
        string extension = Path.GetExtension(path).ToLowerInvariant();
        ImageFormat format = Format(extension) ?? throw InvalidImage();
        if (extension is ".png" or ".jpg" or ".jpeg") return ImageImport.Open(path);

        using var stream = File.OpenRead(path);
        if (stream.Length > ImageImport.MaxFileBytes) throw new InvalidDataException("This image is larger than 32 MB.");
        try
        {
            Size size = extension switch
            {
                ".bmp" => BitmapSize(stream),
                ".gif" => GifSize(stream),
                _ => TiffSize(stream)
            };
            if (size.Width is <= 0 or > 16384 || size.Height is <= 0 or > 16384 ||
                (long)size.Width * size.Height > ImageImport.MaxPixels)
                throw new InvalidDataException("This image exceeds the gallery’s size limit.");
            stream.Position = 0;
            using Image source = Image.FromStream(stream, useEmbeddedColorManagement: true, validateImageData: false);
            if (source.Size != size || source.RawFormat.Guid != format.Guid) throw InvalidImage();
            return new Bitmap(source);
        }
        catch (Exception ex) when (ex is EndOfStreamException or ArgumentException or ExternalException or OutOfMemoryException)
        {
            throw InvalidImage();
        }
    }

    internal static Bitmap Thumbnail(string path, out Size originalSize)
    {
        using Bitmap source = Open(path);
        originalSize = source.Size;
        double scale = Math.Min(1, Math.Min(900d / source.Width, 640d / source.Height));
        return new Bitmap(source, Math.Max(1, (int)(source.Width * scale)), Math.Max(1, (int)(source.Height * scale)));
    }

    internal static string EnsureLocal(string path)
    {
        string full = Path.GetFullPath(path);
        string? root = Path.GetPathRoot(full);
        if (full.StartsWith(@"\\", StringComparison.Ordinal) || root is null ||
            new DriveInfo(root).DriveType == DriveType.Network)
            throw new InvalidDataException("Choose a folder or image on a local drive.");
        // Check ancestors before touching the leaf, so a linked directory cannot
        // cause an incidental read on a different volume or on a network share.
        var segments = new Stack<string>();
        for (string? part = Path.TrimEndingDirectorySeparator(full); part is not null; part = Path.GetDirectoryName(part))
            segments.Push(part);
        foreach (string part in segments)
        {
            if ((File.GetAttributes(part) & (FileAttributes.ReparsePoint | FileAttributes.Offline)) != 0)
                throw new InvalidDataException("Choose a local folder that isn’t a link or an online-only location.");
        }
        return full;
    }

    private static ImageFormat? Format(string extension) => extension.ToLowerInvariant() switch
    {
        ".png" => ImageFormat.Png,
        ".jpg" or ".jpeg" => ImageFormat.Jpeg,
        ".bmp" => ImageFormat.Bmp,
        ".gif" => ImageFormat.Gif,
        ".tiff" or ".tif" => ImageFormat.Tiff,
        _ => null,
    };

    private static Size BitmapSize(Stream stream)
    {
        Span<byte> header = stackalloc byte[26];
        stream.ReadExactly(header);
        if (!header[..2].SequenceEqual("BM"u8)) throw InvalidImage();
        uint dib = BinaryPrimitives.ReadUInt32LittleEndian(header[14..]);
        if (dib == 12)
            return new Size(BinaryPrimitives.ReadUInt16LittleEndian(header[18..]),
                BinaryPrimitives.ReadUInt16LittleEndian(header[20..]));
        int height = BinaryPrimitives.ReadInt32LittleEndian(header[22..]);
        if (dib < 40 || height == int.MinValue) throw InvalidImage();
        return new Size(BinaryPrimitives.ReadInt32LittleEndian(header[18..]), Math.Abs(height));
    }

    private static Size GifSize(Stream stream)
    {
        Span<byte> header = stackalloc byte[10];
        stream.ReadExactly(header);
        if (!header[..6].SequenceEqual("GIF87a"u8) && !header[..6].SequenceEqual("GIF89a"u8)) throw InvalidImage();
        return new Size(BinaryPrimitives.ReadUInt16LittleEndian(header[6..]), BinaryPrimitives.ReadUInt16LittleEndian(header[8..]));
    }

    private static Size TiffSize(Stream stream)
    {
        Span<byte> header = stackalloc byte[8];
        stream.ReadExactly(header);
        bool little = header[..2].SequenceEqual("II"u8);
        if ((!little && !header[..2].SequenceEqual("MM"u8)) || U16(header[2..], little) != 42)
            throw InvalidImage();
        uint offset = U32(header[4..], little);
        if (offset < 8 || offset > stream.Length - 2) throw InvalidImage();
        stream.Position = offset;
        stream.ReadExactly(header[..2]);
        ushort count = U16(header, little);
        if (count > 4096 || count * 12L > stream.Length - stream.Position) throw InvalidImage();
        Span<byte> row = stackalloc byte[12];
        int width = 0, height = 0;
        for (int i = 0; i < count; i++)
        {
            stream.ReadExactly(row);
            ushort tag = U16(row, little), type = U16(row[2..], little);
            if (tag is not (256 or 257)) continue;
            if (U32(row[4..], little) != 1 || type is not (3 or 4)) throw InvalidImage();
            uint value = type == 3 ? U16(row[8..], little) : U32(row[8..], little);
            if (value is 0 or > 16384) throw InvalidImage();
            if (tag == 256) width = (int)value;
            else height = (int)value;
        }
        return new Size(width, height);

        static ushort U16(ReadOnlySpan<byte> b, bool little) => little
            ? BinaryPrimitives.ReadUInt16LittleEndian(b) : BinaryPrimitives.ReadUInt16BigEndian(b);
        static uint U32(ReadOnlySpan<byte> b, bool little) => little
            ? BinaryPrimitives.ReadUInt32LittleEndian(b) : BinaryPrimitives.ReadUInt32BigEndian(b);
    }

    private static InvalidDataException InvalidImage() => new("SharpCap could not decode this image.");
}
