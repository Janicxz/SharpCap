namespace SharpCap;

internal sealed class SettingsWindow : Form
{
    private readonly Label result = new() { Dock = DockStyle.Fill, AutoEllipsis = true,
        TextAlign = ContentAlignment.MiddleLeft, AccessibleName = "Settings status" };

    internal SettingsWindow(Control[] captureOptions, Control[] windowsOptions)
    {
        Text = "SharpCap Settings";
        AccessibleName = "SharpCap Settings";
        AutoScaleMode = AutoScaleMode.Dpi;
        ClientSize = new Size(460, 315);
        MinimumSize = new Size(370, 290);
        StartPosition = FormStartPosition.CenterParent;
        ShowInTaskbar = false;
        MinimizeBox = false;
        MaximizeBox = false;

        var tabs = new TabControl { Name = "SettingsTabs", Dock = DockStyle.Fill };
        tabs.TabPages.Add(CreatePage("Capture", captureOptions));
        tabs.TabPages.Add(CreatePage("Windows", windowsOptions));

        var close = new Button { Text = "Close", AutoSize = true, DialogResult = DialogResult.OK,
            Anchor = AnchorStyles.Right };
        CancelButton = close;
        var footer = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 2,
            RowCount = 1, Margin = Padding.Empty };
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        footer.Controls.Add(result, 0, 0);
        footer.Controls.Add(close, 1, 0);

        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(10),
            ColumnCount = 1, RowCount = 2 };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.Controls.Add(tabs, 0, 0);
        layout.Controls.Add(footer, 0, 1);
        Controls.Add(layout);
    }

    internal void Report(string message) => result.Text = message;

    private static TabPage CreatePage(string title, Control[] controls)
    {
        var page = new TabPage(title) { UseVisualStyleBackColor = true };
        var body = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoScroll = true,
            FlowDirection = FlowDirection.TopDown, WrapContents = false, Padding = new Padding(10) };
        body.Controls.AddRange(controls);
        page.Controls.Add(body);
        return page;
    }
}
