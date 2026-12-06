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
            Check(CaptureHotkeySettings.Load(path) == defaults && defaults.Enabled &&
                defaults.Region == new HotkeyChord(HotkeyModifiers.None, Keys.PrintScreen) && defaults.Validate() is null,
                "Fresh installs must enable Print Screen for region capture.");
            CaptureHotkeySettings.Save(path, options);
            Check(CaptureHotkeySettings.Load(path) == options, "Settings did not persist.");
            var optedOut = new CaptureHotkeyOptions(false, defaults.Screen, CaptureHotkeyOptions.FallbackRegion);
            CaptureHotkeySettings.Save(path, optedOut);
            Check(CaptureHotkeySettings.Load(path) == optedOut, "A saved opt-out was overridden.");
            File.WriteAllText(path, "{}");
            Check(CaptureHotkeySettings.Load(path) == defaults with { Enabled = false }, "Incomplete settings unexpectedly enabled hotkeys.");
            File.WriteAllText(path, "{");
            Check(CaptureHotkeySettings.Load(path) == defaults with { Enabled = false }, "Corrupt settings unexpectedly enabled hotkeys.");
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

            var fallbackCommands = new List<bool>();
            using var fallback = new CaptureHotkeys(fallbackCommands.Add, chord => chord == defaults.Region ? 1409 : null);
            Check(fallback.Apply(defaults) is null && fallback.RegistrationNotice is not null,
                "When Windows holds default Print Screen, SharpCap should register the fallback.");
            fallback.DeliverSmokeMessage(defaults.Screen);
            fallback.DeliverSmokeMessage(CaptureHotkeyOptions.FallbackRegion);
            Check(fallbackCommands.SequenceEqual([false, true]), "The effective fallback did not run region capture.");
            Check(fallback.Apply(defaults with { Screen = reserve.Screen }) is not null &&
                fallback.RegistrationNotice is not null, "A conflict in a custom profile must not replace the previous bindings.");
            Check(fallback.Apply(defaults with { Enabled = false }) is null && fallback.RegistrationNotice is null,
                "Disabling hotkeys left the fallback notice active.");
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
