namespace SharpCap;

internal static class HotkeySmoke
{
    internal static void Run()
    {
        const HotkeyModifiers modifiers = HotkeyModifiers.Control | HotkeyModifiers.Alt | HotkeyModifiers.Shift;
        var defaults = CaptureHotkeyOptions.Defaults;
        var options = new CaptureHotkeyOptions(true, new(modifiers, Keys.F20), new(modifiers, Keys.F21));
        var reserve = new CaptureHotkeyOptions(true, new(modifiers, Keys.F22), new(modifiers, Keys.F23));
        string directory = Path.Combine(Path.GetTempPath(), $"SharpCap-hotkeys-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        try
        {
            string path = Path.Combine(directory, "hotkeys.json");
            Check(CaptureHotkeySettings.Load(path) == defaults && !defaults.Enabled, "Shortcuts must be off by default.");
            CaptureHotkeySettings.Save(path, options);
            Check(CaptureHotkeySettings.Load(path) == options, "Settings did not persist.");
            File.WriteAllText(path, "{}");
            Check(CaptureHotkeySettings.Load(path) == defaults, "Missing shortcut fields did not restore defaults.");
            File.WriteAllText(path, "{");
            Check(CaptureHotkeySettings.Load(path) == defaults, "Corrupt settings changed the defaults.");
            Check((options with { Region = options.Screen }).Validate() is not null, "Duplicate shortcuts were accepted.");
            Check((options with { Region = new(0, Keys.A) }).Validate() is not null, "Unmodified letters were accepted.");
            Check((options with { Region = new(modifiers, Keys.F12) }).Validate() is not null, "Debugger-reserved F12 was accepted.");

            var commands = new List<bool>();
            using var primary = new CaptureHotkeys(commands.Add);
            using var contender = new CaptureHotkeys(_ => throw new InvalidOperationException("Unexpected dispatch to contender."));
            Check(primary.Apply(options) is null && contender.Apply(reserve) is null, "Windows did not register the test shortcuts.");
            primary.DeliverSmokeMessage(options.Screen);
            primary.DeliverSmokeMessage(options.Region);
            Check(commands.SequenceEqual([false, true]), "Shortcut dispatch did not route screen and region separately.");

            var proposed = options with { Screen = new(modifiers, Keys.F24), Region = reserve.Screen };
            Check(primary.Apply(proposed) is not null, "A reserved chord did not report a conflict.");
            primary.DeliverSmokeMessage(options.Screen);
            Check(!commands[^1], "A failed rebind unexpectedly discarded the previous registration.");
            Check(contender.Apply(reserve with { Region = proposed.Screen }) is null,
                "A failed rebind did not release its staged shortcut.");

            var swapped = options with { Screen = options.Region, Region = options.Screen };
            Check(primary.Apply(swapped) is null, "Could not swap two already registered chords.");
            primary.DeliverSmokeMessage(options.Screen);
            Check(commands[^1], "Swapping bindings did not change command routing.");
            Check(primary.Apply(options with { Enabled = false }) is null &&
                contender.Apply(options) is null, "Disabling hotkeys did not release the registered chords.");
            contender.Dispose();
            Check(primary.Apply(options) is null, "Disposing the previous owner did not release its registrations.");
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    private static void Check(bool success, string message)
    {
        if (!success) throw new InvalidDataException(message);
    }
}
