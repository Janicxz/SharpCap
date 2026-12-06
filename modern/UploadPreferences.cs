namespace SharpCap;

internal static class UploadPreferences
{
    internal static string DefaultPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SharpCap", "upload-endpoint.txt");

    internal static string? Load(string path)
    {
        try
        {
            using var reader = File.OpenText(path);
            char[] chars = new char[4097];
            int count = reader.ReadBlock(chars, 0, chars.Length);
            if (count >= chars.Length) return null;
            return TryEndpoint(new string(chars, 0, count).Trim(), out Uri? address) ? address!.AbsoluteUri : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    internal static void Save(string path, string? endpoint)
    {
        if (endpoint is null)
        {
            if (File.Exists(path)) File.Delete(path);
            return;
        }
        if (!TryEndpoint(endpoint, out Uri? address)) throw new ArgumentException("Only a clean HTTPS endpoint can be stored.");
        string folder = Path.GetDirectoryName(Path.GetFullPath(path))!;
        Directory.CreateDirectory(folder);
        string temporary = Path.Combine(folder, $".upload-endpoint-{Guid.NewGuid():N}.tmp");
        try
        {
            File.WriteAllText(temporary, address!.AbsoluteUri);
            File.Move(temporary, path, overwrite: true);
        }
        finally
        {
            File.Delete(temporary);
        }
    }

    private static bool TryEndpoint(string value, out Uri? endpoint) =>
        CustomHttpsUploader.TryHttpsUri(value, out endpoint) && endpoint is not null &&
        endpoint.Query.Length == 0 && endpoint.Fragment.Length == 0;
}
