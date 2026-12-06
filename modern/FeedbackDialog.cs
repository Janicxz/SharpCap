namespace SharpCap;

internal sealed class FeedbackDialog : Form
{
    private readonly CheckBox banners;
    private readonly CheckBox sounds;
    private readonly CheckBox savedImages;
    internal FeedbackOptions Selection => new(banners.Checked, sounds.Checked, savedImages.Checked);

    internal FeedbackDialog(FeedbackOptions options, IReadOnlyList<string> diagnostics)
    {
        Text = "Capture feedback";
        AutoScaleMode = AutoScaleMode.Dpi;
        ClientSize = new Size(520, 325);
        MinimumSize = new Size(440, 290);
        StartPosition = FormStartPosition.CenterParent;
        ShowInTaskbar = false;

        savedImages = new CheckBox { Text = "Show Windows notifications for saved images", Checked = options.SavedImageNotifications, AutoSize = true };
        banners = new CheckBox { Text = "Show Windows notifications for other events", Checked = options.TrayNotifications, AutoSize = true };
        sounds = new CheckBox { Text = "Play a Windows event sound", Checked = options.EventSounds, AutoSize = true };
        var recent = new TextBox
        {
            Dock = DockStyle.Fill, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical,
            AccessibleName = "Recent capture events", WordWrap = false,
            Text = diagnostics.Count == 0 ? "No events yet." : string.Join(Environment.NewLine, diagnostics)
        };

        var optionsPanel = new FlowLayoutPanel
        {
            Dock = DockStyle.Top, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
            FlowDirection = FlowDirection.TopDown, WrapContents = false, Padding = new Padding(6)
        };
        optionsPanel.Controls.AddRange([savedImages, banners, sounds,
            new Label { Text = "Recent events (this session only)", AutoSize = true, Margin = new Padding(3, 10, 3, 2) }]);
        var save = new Button { Text = "OK", DialogResult = DialogResult.OK, AutoSize = true };
        var cancel = new Button { Text = "Cancel", DialogResult = DialogResult.Cancel, AutoSize = true };
        var footer = new FlowLayoutPanel
        {
            Dock = DockStyle.Bottom, AutoSize = true, FlowDirection = FlowDirection.RightToLeft,
            WrapContents = false, Padding = new Padding(6)
        };
        footer.Controls.AddRange([cancel, save]);
        AcceptButton = save;
        CancelButton = cancel;
        Controls.Add(recent);
        Controls.Add(optionsPanel);
        Controls.Add(footer);
    }
}
