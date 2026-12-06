using System.Globalization;

namespace SharpCap;

internal static class RegionAccent
{
    internal static Color Default => Color.Gold;
    internal static string PathFor(string captureSettings) =>
        Path.Combine(Path.GetDirectoryName(Path.GetFullPath(captureSettings))!, "region-accent.txt");

    internal static Color Load(string path)
    {
        try
        {
            // The setting fits in six ASCII hex digits, plus a possible newline.
            using var reader = File.OpenText(path);
            var buffer = new char[16];
            int length = reader.ReadBlock(buffer, 0, buffer.Length);
            var value = buffer.AsSpan(0, length).Trim();
            if (length < buffer.Length && value.Length == 6 &&
                int.TryParse(value, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out int rgb))
                return Color.FromArgb(unchecked((int)0xff000000) | rgb);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        return Default;
    }

    internal static void Save(string path, Color color)
    {
        string folder = Path.GetDirectoryName(Path.GetFullPath(path))!;
        Directory.CreateDirectory(folder);
        string temporary = Path.Combine(folder, $".region-accent-{Guid.NewGuid():N}.tmp");
        try
        {
            File.WriteAllText(temporary, (color.ToArgb() & 0x00ffffff).ToString("X6", CultureInfo.InvariantCulture));
            File.Move(temporary, path, overwrite: true);
        }
        finally { File.Delete(temporary); }
    }
}
