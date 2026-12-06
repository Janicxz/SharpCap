using Microsoft.Win32;

namespace SharpCap;

internal enum ExplorerVerbState { Missing, Owned, Foreign }

internal interface IExplorerVerbStore
{
    ExplorerVerbState Read(string extension);
    void Write(string extension, string command);
    void Remove(string extension);
}

internal sealed class ExplorerHandoff(IExplorerVerbStore store)
{
    internal static IReadOnlyList<string> Extensions { get; } = [".png", ".jpg", ".jpeg"];

    internal bool IsRegistered() => Extensions.Any(extension => store.Read(extension) == ExplorerVerbState.Owned);

    internal static string BuildCommand(string executable)
    {
        if (!Path.IsPathFullyQualified(executable) || executable.StartsWith(@"\\", StringComparison.Ordinal) ||
            executable.Contains('"') || executable.Contains('%') || executable.Any(char.IsControl) ||
            !string.Equals(Path.GetFileName(executable), "SharpCap.exe", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Run the packaged SharpCap.exe to enable the Explorer menu.");

        return $"\"{executable}\" --open \"%1\"";
    }

    internal void Enable(string executable)
    {
        string command = BuildCommand(executable);
        if (Extensions.Any(extension => store.Read(extension) == ExplorerVerbState.Foreign))
            throw new InvalidOperationException("A conflicting Explorer menu entry already exists. It was not changed.");

        foreach (string extension in Extensions)
            store.Write(extension, command);
    }

    internal void Disable()
    {
        foreach (string extension in Extensions)
        {
            if (store.Read(extension) == ExplorerVerbState.Owned)
                store.Remove(extension);
        }
    }
}

internal sealed class RegistryExplorerVerbStore : IExplorerVerbStore
{
    private const string OwnerValue = "SharpCapOwner";
    private const string Owner = "Janicxz.SharpCap.OpenImage.v1";
    private static string KeyPath(string extension)
    {
        if (!ExplorerHandoff.Extensions.Contains(extension, StringComparer.Ordinal))
            throw new ArgumentOutOfRangeException(nameof(extension));
        return $@"Software\Classes\SystemFileAssociations\{extension}\shell\Janicxz.SharpCap.OpenImage";
    }

    public ExplorerVerbState Read(string extension)
    {
        using RegistryKey? key = Registry.CurrentUser.OpenSubKey(KeyPath(extension));
        return State(key);
    }

    private static ExplorerVerbState State(RegistryKey? key)
    {
        if (key is null)
            return ExplorerVerbState.Missing;
        // Don't recursively remove keys that contain anything unexpected, even if marked as ours.
        if (key.GetValue(OwnerValue) is not string value || value != Owner ||
            key.GetValueNames().Any(name => name != "" && name != OwnerValue) ||
            key.GetSubKeyNames().Any(name => !string.Equals(name, "command", StringComparison.OrdinalIgnoreCase)))
            return ExplorerVerbState.Foreign;
        using RegistryKey? command = key.OpenSubKey("command");
        return command is not null && (command.SubKeyCount != 0 || command.GetValueNames().Any(name => name != ""))
            ? ExplorerVerbState.Foreign : ExplorerVerbState.Owned;
    }

    public void Write(string extension, string commandLine)
    {
        if (Read(extension) == ExplorerVerbState.Foreign)
            throw new InvalidOperationException("A conflicting Explorer menu entry already exists. It was not changed.");

        using RegistryKey key = Registry.CurrentUser.CreateSubKey(KeyPath(extension));
        key.SetValue(OwnerValue, Owner, RegistryValueKind.String);
        key.SetValue("", "Open in SharpCap", RegistryValueKind.String);
        using RegistryKey command = key.CreateSubKey("command");
        command.SetValue("", commandLine, RegistryValueKind.String);
    }

    public void Remove(string extension)
    {
        if (Read(extension) == ExplorerVerbState.Owned)
            Registry.CurrentUser.DeleteSubKeyTree(KeyPath(extension), throwOnMissingSubKey: false);
    }
}
