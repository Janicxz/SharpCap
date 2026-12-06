using System.Runtime.InteropServices;
using System.Text.Json;

namespace SharpCap;

[Flags]
internal enum HotkeyModifiers : uint { None = 0, Alt = 1, Control = 2, Shift = 4 }

internal readonly record struct HotkeyChord(HotkeyModifiers Modifiers, Keys Key)
{
    internal static Keys[] AvailableKeys { get; } =
        Enumerable.Range((int)Keys.F1, 24).Select(value => (Keys)value).Where(key => key != Keys.F12)
        .Concat(Enumerable.Range((int)Keys.A, 26).Select(value => (Keys)value))
        .Concat(Enumerable.Range((int)Keys.D0, 10).Select(value => (Keys)value))
        .Append(Keys.PrintScreen).ToArray();

    internal bool IsValid => AvailableKeys.Contains(Key) && Modifiers != HotkeyModifiers.None &&
        (Modifiers & ~(HotkeyModifiers.Control | HotkeyModifiers.Alt | HotkeyModifiers.Shift)) == 0 &&
        (Key < Keys.D0 || Key > Keys.Z || (Modifiers & (HotkeyModifiers.Control | HotkeyModifiers.Alt)) != 0);

    internal static string KeyName(Keys key) => key switch
    {
        >= Keys.D0 and <= Keys.D9 => ((int)key - (int)Keys.D0).ToString(),
        Keys.PrintScreen => "Print Screen",
        _ => key.ToString()
    };

    public override string ToString()
    {
        string prefix = "";
        if (Modifiers.HasFlag(HotkeyModifiers.Control)) prefix += "Ctrl+";
        if (Modifiers.HasFlag(HotkeyModifiers.Alt)) prefix += "Alt+";
        if (Modifiers.HasFlag(HotkeyModifiers.Shift)) prefix += "Shift+";
        return prefix + KeyName(Key);
    }
}

internal sealed record CaptureHotkeyOptions(bool Enabled, HotkeyChord Screen, HotkeyChord Region)
{
    internal static CaptureHotkeyOptions Defaults { get; } = new(false,
        new(HotkeyModifiers.Control | HotkeyModifiers.Shift, Keys.F9),
        new(HotkeyModifiers.Control | HotkeyModifiers.Shift, Keys.F10));

    internal string? Validate()
    {
        if (!Enabled) return null;
        if (!Screen.IsValid || !Region.IsValid)
            return "Each shortcut needs a modifier; letters and digits need Ctrl or Alt.";
        if (Screen == Region)
            return "Screen and region capture must use different shortcuts.";
        return null;
    }
}

internal static class CaptureHotkeySettings
{
    internal static string DefaultPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SharpCap", "hotkeys.json");

    internal static CaptureHotkeyOptions Load(string path)
    {
        try
        {
            var options = JsonSerializer.Deserialize<CaptureHotkeyOptions>(File.ReadAllText(path));
            return options is not null && options.Screen.IsValid && options.Region.IsValid && options.Screen != options.Region
                ? options : CaptureHotkeyOptions.Defaults;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            return CaptureHotkeyOptions.Defaults;
        }
    }

    internal static void Save(string path, CaptureHotkeyOptions options)
    {
        string folder = Path.GetDirectoryName(Path.GetFullPath(path))!;
        Directory.CreateDirectory(folder);
        string temporary = Path.Combine(folder, $".hotkeys-{Guid.NewGuid():N}.tmp");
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

/// <summary>Owns only Windows registrations for the two explicitly configured capture commands.
/// The hidden window remains usable while the UI is hidden in the tray.</summary>
internal sealed class CaptureHotkeys : NativeWindow, IDisposable
{
    private const int WmHotkey = 0x0312;
    private const uint ModNoRepeat = 0x4000;
    private const int ErrorHotkeyAlreadyRegistered = 1409;
    private readonly Dictionary<HotkeyChord, int> active = [];
    private readonly Action<bool> capture;
    private int nextId = 1;
    private CaptureHotkeyOptions current = CaptureHotkeyOptions.Defaults;

    internal CaptureHotkeys(Action<bool> capture)
    {
        this.capture = capture;
        CreateHandle(new CreateParams { Caption = "SharpCap hotkeys", Parent = new IntPtr(-3) }); // HWND_MESSAGE
    }

    internal string? Apply(CaptureHotkeyOptions options)
    {
        if (options.Validate() is { } problem) return problem;
        var desired = options.Enabled ? new[] { options.Screen, options.Region } : [];
        var staged = new Dictionary<HotkeyChord, int>();

        // Keep old shortcuts until every new one has registered. A conflict doesn't discard the old settings.
        foreach (var chord in desired)
        {
            if (active.ContainsKey(chord)) continue;
            if (nextId > 0xBFFF)
            {
                Release(staged.Values);
                return "Too many shortcut changes in this session. Restart SharpCap and try again.";
            }
            int id = nextId++;
            if (!RegisterHotKey(Handle, id, (uint)chord.Modifiers | ModNoRepeat, (uint)chord.Key))
            {
                int error = Marshal.GetLastPInvokeError();
                Release(staged.Values);
                return error == ErrorHotkeyAlreadyRegistered
                    ? $"{chord} is already in use. Choose another shortcut."
                    : $"Windows couldn't register {chord} (error {error}). Choose another shortcut.";
            }
            staged.Add(chord, id);
        }

        foreach (var chord in active.Keys.Except(desired).ToArray())
        {
            UnregisterHotKey(Handle, active[chord]);
            active.Remove(chord);
        }
        foreach (var entry in staged) active.Add(entry.Key, entry.Value);
        current = options;
        return null;
    }

    protected override void WndProc(ref Message message)
    {
        if (message.Msg == WmHotkey && current.Enabled)
        {
            int id = unchecked((int)message.WParam.ToInt64());
            int data = unchecked((int)message.LParam.ToInt64());
            var chord = new HotkeyChord((HotkeyModifiers)(data & 0x7), (Keys)((data >> 16) & 0xFFFF));
            if (active.TryGetValue(chord, out int expected) && expected == id)
            {
                capture(chord == current.Region);
                return;
            }
        }
        base.WndProc(ref message);
    }

    private void Release(IEnumerable<int> ids)
    {
        foreach (int id in ids) UnregisterHotKey(Handle, id);
    }

    public void Dispose()
    {
        if (Handle == IntPtr.Zero) return;
        Release(active.Values);
        active.Clear();
        DestroyHandle();
    }

    // Exercises the same registered message path without moving the real cursor or pressing any key.
    internal void DeliverSmokeMessage(HotkeyChord chord)
    {
        if (!active.TryGetValue(chord, out int id))
            throw new InvalidOperationException("The test shortcut is not registered.");
        SendMessage(Handle, WmHotkey, new IntPtr(id), new IntPtr(((int)chord.Key << 16) | (int)chord.Modifiers));
    }

    [DllImport("user32.dll", ExactSpelling = true, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool RegisterHotKey(IntPtr window, int id, uint modifiers, uint key);

    [DllImport("user32.dll", ExactSpelling = true, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool UnregisterHotKey(IntPtr window, int id);

    [DllImport("user32.dll", EntryPoint = "SendMessageW", ExactSpelling = true)]
    private static extern IntPtr SendMessage(IntPtr window, int message, IntPtr wParam, IntPtr lParam);
}
