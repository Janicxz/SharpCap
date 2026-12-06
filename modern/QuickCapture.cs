using System.Runtime.InteropServices;
using System.Text.Json;

namespace SharpCap;

// SavePng retains its original JSON name for existing preference files; it now enables saving in the selected format.
internal sealed record QuickCaptureOptions(
    bool CopyImage = false, bool SavePng = true, string? Folder = null, ImageExportOptions? Export = null,
    string? LastSavedFolder = null, bool CopySavedImage = true)
{
    internal ImageExportOptions Output => (Export ?? new()).Normalized();
    internal string OutputFolder => ResolveOutputFolder();
    internal bool UsesDefaultFolder => string.IsNullOrWhiteSpace(Folder);

    private static string DefaultOutputFolder
    {
        get
        {
            string pictures = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures, Environment.SpecialFolderOption.DoNotVerify);
            if (string.IsNullOrWhiteSpace(pictures))
                pictures = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Pictures");
            return Path.Combine(pictures, "SharpCap");
        }
    }

    internal string ResolveOutputFolder(string? defaultFolder = null) =>
        UsesDefaultFolder ? defaultFolder ?? DefaultOutputFolder : Folder!;

    // A configured but missing folder is not silently recreated or replaced.
    internal string PrepareOutputFolder(string? defaultFolder = null)
    {
        string path = ResolveOutputFolder(defaultFolder);
        if (UsesDefaultFolder) Directory.CreateDirectory(path);
        else if (!Directory.Exists(path)) throw new DirectoryNotFoundException("The selected save folder is unavailable.");
        return path;
    }
}

internal static class QuickCaptureSettings
{
    internal static string DefaultPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SharpCap", "quick-capture.json");

    internal static QuickCaptureOptions Load(string path)
    {
        try
        {
            return JsonSerializer.Deserialize<QuickCaptureOptions>(File.ReadAllText(path)) ?? new(SavePng: false);
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            return new();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            // Do not turn on automatic output if existing preferences cannot be read.
            return new(SavePng: false);
        }
    }

    internal static void Save(string path, QuickCaptureOptions options)
    {
        string folder = Path.GetDirectoryName(Path.GetFullPath(path))!;
        Directory.CreateDirectory(folder);
        string temporary = Path.Combine(folder, $".settings-{Guid.NewGuid():N}.tmp");
        try
        {
            File.WriteAllText(temporary, JsonSerializer.Serialize(options));
            File.Move(temporary, path, overwrite: true);
        }
        finally
        {
            File.Delete(temporary);
        }
    }
}

internal sealed record QuickCaptureResult(bool Copied, string? SavedPath, string? CopyError, string? SaveError)
{
    internal bool AllSucceeded => (Copied || SavedPath is not null) && CopyError is null && SaveError is null;

    internal string? StatusText()
    {
        var parts = new List<string>(4);
        if (Copied) parts.Add("Image copied");
        if (SavedPath is not null) parts.Add($"Saved {Path.GetFileName(SavedPath)}");
        if (CopyError is not null) parts.Add(CopyError);
        if (SaveError is not null) parts.Add(SaveError);
        return parts.Count == 0 ? null : string.Join(" · ", parts);
    }
}

internal static class QuickCapture
{
    internal static QuickCaptureResult Run(Image image, QuickCaptureOptions options, Action<Image> copy, string? defaultFolder = null)
    {
        bool copied = false;
        string? saved = null, copyError = null, saveError = null;
        Bitmap? exported = null;
        if (options.SavePng)
        {
            try
            {
                string folder = options.PrepareOutputFolder(defaultFolder);
                string suffix = Guid.NewGuid().ToString("N")[..8];
                ImageExportOptions output = options.Output;
                string path = Path.Combine(folder, $"SharpCap-{DateTime.Now:yyyyMMdd-HHmmssfff}-{suffix}.{output.Extension}");
                exported = ImageExport.Save(image, path, output, overwrite: false, prepareClipboard: options.CopySavedImage);
                saved = path;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ExternalException or ArgumentException)
            {
                saveError = "Could not save to the capture folder. Use Save As to retry.";
            }
        }

        if (saved is not null && options.CopySavedImage)
        {
            using (exported) copyError = CopySavedImage(exported, copy);
            copied = copyError is null;
        }
        else if (options.CopyImage)
        {
            try
            {
                copy(image);
                copied = true;
            }
            catch (ExternalException)
            {
                copyError = "Clipboard busy. Use Copy image to retry.";
            }
        }

        return new(copied, saved, copyError, saveError);
    }

    internal static string? CopySavedImage(Bitmap? exported, Action<Image> copy)
    {
        if (exported is null)
            return "The image was saved, but SharpCap could not prepare it for the clipboard.";
        try
        {
            copy(exported);
            return null;
        }
        catch (ExternalException)
        {
            return "Clipboard busy; the image was still saved.";
        }
    }
}
