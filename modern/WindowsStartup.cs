using Microsoft.Win32;

namespace SharpCap;

internal interface IStartupStore
{
    string? Read();
    void Write(string command);
    void Remove();
}

internal sealed class StartupRegistryStore : IStartupStore
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "Janicxz.SharpCap";

    public string? Read()
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunKey);
        return key?.GetValue(ValueName) as string;
    }

    public void Write(string command)
    {
        using var key = Registry.CurrentUser.CreateSubKey(RunKey)
            ?? throw new IOException("Windows did not make the startup settings available.");
        key.SetValue(ValueName, command, RegistryValueKind.String);
    }

    public void Remove()
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunKey, writable: true);
        key?.DeleteValue(ValueName, throwOnMissingValue: false);
    }
}

internal sealed class WindowsStartup(IStartupStore store)
{
    internal string? Current => store.Read();

    internal void Enable(string executable)
    {
        string path = Path.GetFullPath(executable);
        if (!Path.GetFileName(path).Equals("SharpCap.exe", StringComparison.OrdinalIgnoreCase) ||
            !File.Exists(path) || path.Any(c => c is '"' || char.IsControl(c)))
            throw new InvalidOperationException("Startup needs a packaged SharpCap.exe.");
        // Windows Run commands are limited in length. Avoid saving a silently broken command.
        string command = $"\"{path}\" --startup";
        if (command.Length > 259) throw new InvalidOperationException("Extract SharpCap to a shorter path first.");
        store.Write(command);
    }

    internal void Disable() => store.Remove();
}

internal static class StartupSmoke
{
    internal static void Run()
    {
        var memory = new TestStartupStore();
        var startup = new WindowsStartup(memory);
        if (startup.Current is not null) throw new InvalidDataException("Startup should begin disabled.");
        string folder = Path.Combine(Path.GetTempPath(), $"SharpCap startup fixture {Guid.NewGuid():N}");
        Directory.CreateDirectory(folder);
        try
        {
            string fakeExe = Path.Combine(folder, "SharpCap.exe");
            File.WriteAllText(fakeExe, "synthetic path fixture, not executable");
            startup.Enable(fakeExe);
            if (startup.Current != $"\"{fakeExe}\" --startup")
                throw new InvalidDataException("Startup command did not safely quote its exact path.");
            try
            {
                startup.Enable(Path.Combine(folder, "dotnet.exe"));
                throw new InvalidDataException("Startup accepted the wrong executable.");
            }
            catch (InvalidOperationException) { }
            startup.Disable();
            if (startup.Current is not null) throw new InvalidDataException("Startup did not turn off.");
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    private sealed class TestStartupStore : IStartupStore
    {
        private string? value;
        public string? Read() => value;
        public void Write(string command) => value = command;
        public void Remove() => value = null;
    }
}
