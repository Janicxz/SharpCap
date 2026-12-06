using System.Buffers.Binary;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace SharpCap;

internal static class ImageImport
{
    internal const long MaxFileBytes = 32 * 1024 * 1024;
    internal const long MaxPixels = 32_000_000;
    private const int MaxDimension = 16_384;
    internal const string FileFilter = "PNG and JPEG images (*.png;*.jpg;*.jpeg)|*.png;*.jpg;*.jpeg";

    // Always return a detached bitmap; consumers can immediately move or delete the original.
    internal static Bitmap Open(string path)
    {
        try
        {
            string fullPath = Path.GetFullPath(path);
            string extension = Path.GetExtension(fullPath).ToLowerInvariant();
            if (extension is not (".png" or ".jpg" or ".jpeg"))
                throw new InvalidDataException("Choose a PNG or JPEG image.");

            string? root = Path.GetPathRoot(fullPath);
            if (fullPath.StartsWith(@"\\", StringComparison.Ordinal) || root is null ||
                new DriveInfo(root).DriveType == DriveType.Network)
                throw new InvalidDataException("Choose an image from a local drive.");

            using var stream = new FileStream(fullPath, FileMode.Open, FileAccess.Read, FileShare.Read);
            if (stream.Length > MaxFileBytes)
                throw new InvalidDataException("The image file is larger than 32 MB.");

            bool png = extension == ".png";
            Size size = png ? ReadPngSize(stream) : ReadJpegSize(stream);
            if (size.Width <= 0 || size.Height <= 0)
                throw InvalidImage();
            if (size.Width > MaxDimension || size.Height > MaxDimension || (long)size.Width * size.Height > MaxPixels)
                throw new InvalidDataException("The image is too large to open (32 megapixels or 16,384 pixels per side).");

            stream.Position = 0;
            return Decode(stream, size, png ? ImageFormat.Png : ImageFormat.Jpeg);
        }
        catch (EndOfStreamException)
        {
            throw InvalidImage();
        }
        catch (FileNotFoundException)
        {
            throw new InvalidDataException("That image file no longer exists.");
        }
        catch (DirectoryNotFoundException)
        {
            throw new InvalidDataException("That image file no longer exists.");
        }
        catch (ArgumentException)
        {
            throw new InvalidDataException("The image path is invalid.");
        }
        catch (UnauthorizedAccessException)
        {
            throw new InvalidDataException("SharpCap does not have permission to read that image.");
        }
        catch (IOException)
        {
            throw new InvalidDataException("Could not read the image. Check that the file is available.");
        }
    }

    private static Bitmap Decode(Stream stream, Size size, ImageFormat expectedFormat)
    {
        try
        {
            using Image source = Image.FromStream(stream, useEmbeddedColorManagement: true, validateImageData: true);
            if (source.Size != size || source.RawFormat.Guid != expectedFormat.Guid)
                throw InvalidImage();
            return new Bitmap(source);
        }
        catch (Exception ex) when (ex is ArgumentException or ExternalException or OutOfMemoryException)
        {
            throw InvalidImage();
        }
    }

    private static Size ReadPngSize(Stream stream)
    {
        Span<byte> header = stackalloc byte[24];
        stream.ReadExactly(header);
        ReadOnlySpan<byte> signature = [137, 80, 78, 71, 13, 10, 26, 10];
        if (!header[..8].SequenceEqual(signature) ||
            BinaryPrimitives.ReadUInt32BigEndian(header[8..12]) != 13 ||
            !header[12..16].SequenceEqual("IHDR"u8))
            throw InvalidImage();

        return new Size(BinaryPrimitives.ReadInt32BigEndian(header[16..20]), BinaryPrimitives.ReadInt32BigEndian(header[20..24]));
    }

    private static Size ReadJpegSize(Stream stream)
    {
        if (stream.ReadByte() != 0xff || stream.ReadByte() != 0xd8)
            throw InvalidImage();

        Span<byte> lengthBytes = stackalloc byte[2];
        Span<byte> frameHeader = stackalloc byte[5];
        while (stream.Position < stream.Length)
        {
            if (stream.ReadByte() != 0xff)
                throw InvalidImage();

            int marker;
            do { marker = stream.ReadByte(); } while (marker == 0xff);
            if (marker is < 0 or 0 or 0xd9 or 0xda)
                break;
            if (marker == 1 || marker is >= 0xd0 and <= 0xd8)
                continue;

            stream.ReadExactly(lengthBytes);
            int payloadLength = BinaryPrimitives.ReadUInt16BigEndian(lengthBytes) - lengthBytes.Length;
            if (payloadLength < 0 || stream.Length - stream.Position < payloadLength)
                throw InvalidImage();

            if (marker is >= 0xc0 and <= 0xcf and not (0xc4 or 0xc8 or 0xcc))
            {
                if (payloadLength < frameHeader.Length)
                    throw InvalidImage();
                stream.ReadExactly(frameHeader);
                int height = BinaryPrimitives.ReadUInt16BigEndian(frameHeader[1..3]);
                int width = BinaryPrimitives.ReadUInt16BigEndian(frameHeader[3..5]);
                return new Size(width, height);
            }
            stream.Seek(payloadLength, SeekOrigin.Current);
        }
        throw InvalidImage();
    }

    private static InvalidDataException InvalidImage() =>
        new("The file is not a valid PNG or JPEG matching its extension.");
}
