namespace SharpCap;

internal sealed class HotkeyOptionsDialog : Form
{
    private sealed record KeyChoice(Keys Value)
    {
        public override string ToString() => HotkeyChord.KeyName(Value);
    }

    private sealed class ChordEditor(string action, HotkeyChord initial)
    {
        private readonly CheckBox control = new() { Text = "Ctrl", AutoSize = true, AccessibleName = action + " Ctrl",
            Checked = initial.Modifiers.HasFlag(HotkeyModifiers.Control) };
        private readonly CheckBox alt = new() { Text = "Alt", AutoSize = true, AccessibleName = action + " Alt",
            Checked = initial.Modifiers.HasFlag(HotkeyModifiers.Alt) };
        private readonly CheckBox shift = new() { Text = "Shift", AutoSize = true, AccessibleName = action + " Shift",
            Checked = initial.Modifiers.HasFlag(HotkeyModifiers.Shift) };
        private readonly ComboBox key = new() { Width = 125, DropDownStyle = ComboBoxStyle.DropDownList,
            AccessibleName = action + " key" };

        internal FlowLayoutPanel CreateRow()
        {
            key.Items.AddRange(HotkeyChord.AvailableKeys.Select(value => new KeyChoice(value)).ToArray());
            key.SelectedIndex = Array.IndexOf(HotkeyChord.AvailableKeys, initial.Key);
            var row = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(3, 5, 3, 4) };
            row.Controls.Add(new Label { Text = action, Width = 115, Margin = new Padding(3, 7, 7, 3) });
            row.Controls.AddRange([control, alt, shift, key]);
            return row;
        }

        internal HotkeyChord Chord => new(
            (control.Checked ? HotkeyModifiers.Control : 0) | (alt.Checked ? HotkeyModifiers.Alt : 0) |
            (shift.Checked ? HotkeyModifiers.Shift : 0), (key.SelectedItem as KeyChoice)?.Value ?? Keys.None);
    }

    internal HotkeyOptionsDialog(CaptureHotkeyOptions initial, Func<CaptureHotkeyOptions, string?> apply)
    {
        Text = "Capture hotkeys";
        AutoScaleMode = AutoScaleMode.Dpi;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterParent;
        SizeGripStyle = SizeGripStyle.Hide;
        ShowInTaskbar = false;
        MinimizeBox = MaximizeBox = false;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;

        var enable = new CheckBox { Text = "Enable global capture hotkeys", AutoSize = true, Checked = initial.Enabled };
        var screen = new ChordEditor("Capture screen", initial.Screen);
        var region = new ChordEditor("Capture region", initial.Region);
        var screenRow = screen.CreateRow();
        var regionRow = region.CreateRow();
        screenRow.Enabled = regionRow.Enabled = enable.Checked;
        enable.CheckedChanged += (_, _) => screenRow.Enabled = regionRow.Enabled = enable.Checked;
        var help = new Label { Text = "Shortcuts work while SharpCap is open or in the tray. If Windows won’t register the default Print Screen shortcut, SharpCap tries Ctrl+Shift+F10 instead.",
            AutoSize = true, MaximumSize = new Size(425, 0), Margin = new Padding(3, 3, 3, 8) };
        var error = new Label { AutoSize = true, MaximumSize = new Size(405, 0),
            AccessibleName = "Shortcut registration error", ForeColor = SystemColors.HotTrack };
        var confirm = new Button { Text = "Apply", AutoSize = true };
        var cancel = new Button { Text = "Cancel", AutoSize = true, DialogResult = DialogResult.Cancel };
        confirm.Click += (_, _) =>
        {
            var options = enable.Checked ? new CaptureHotkeyOptions(true, screen.Chord, region.Chord)
                : initial with { Enabled = false };
            if (apply(options) is { } problem)
            {
                error.Text = problem;
                return;
            }
            DialogResult = DialogResult.OK;
        };
        AcceptButton = confirm;
        CancelButton = cancel;

        var buttons = new FlowLayoutPanel { AutoSize = true, WrapContents = false };
        buttons.Controls.AddRange([confirm, cancel]);
        var layout = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
            FlowDirection = FlowDirection.TopDown, WrapContents = false, Padding = new Padding(12) };
        layout.Controls.AddRange([help, enable, screenRow, regionRow, error, buttons]);
        Controls.Add(layout);
    }
}
