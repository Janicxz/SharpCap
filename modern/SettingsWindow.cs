namespace SharpCap;

internal sealed class SettingsWindow : Form
{
    private readonly Label result = new()
    {
        AutoSize = true, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft,
        Margin = new Padding(0, 5, 12, 5), AccessibleName = "Settings status",
    };
    private readonly Font headingFont;
    private readonly Font sectionFont;

    internal SettingsWindow(Control[] captureOptions, Control[] windowsOptions)
    {
        Text = "SharpCap Settings";
        AccessibleName = "SharpCap Settings";
        AutoScaleDimensions = new SizeF(96, 96);
        AutoScaleMode = AutoScaleMode.Dpi;
        ClientSize = new Size(620, 570);
        MinimumSize = new Size(500, 400);
        StartPosition = FormStartPosition.CenterParent;
        ShowInTaskbar = false;
        MinimizeBox = false;
        MaximizeBox = false;

        headingFont = new Font(Font.FontFamily, 17, FontStyle.Bold);
        sectionFont = new Font(Font, FontStyle.Bold);

        var tabs = new TabControl { Name = "SettingsTabs", Dock = DockStyle.Fill, Margin = Padding.Empty };
        tabs.TabPages.Add(CreateCapturePage(captureOptions));
        tabs.TabPages.Add(CreateWindowsPage(windowsOptions));

        var close = new Button
        {
            Name = "CloseSettingsButton", Text = "Close", AutoSize = true,
            MinimumSize = new Size(92, 30), DialogResult = DialogResult.OK,
            Anchor = AnchorStyles.Right, Margin = Padding.Empty,
        };
        CancelButton = close;
        var footer = CreateTable(columns: 2);
        footer.Margin = new Padding(0, 10, 0, 0);
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        int footerRow = AddRow(footer);
        footer.Controls.Add(result, 0, footerRow);
        footer.Controls.Add(close, 1, footerRow);
        footer.SizeChanged += (_, _) => ConstrainWidth(result, footer.ClientSize.Width - close.Width - result.Margin.Horizontal);

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4, Padding = new Padding(16, 12, 16, 12),
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.Controls.Add(new Label
        {
            Text = "Settings", AutoSize = true, Font = headingFont, Margin = new Padding(0, 0, 0, 4),
        }, 0, 0);
        layout.Controls.Add(new Label
        {
            Text = "Changes apply as you make them.", AutoSize = true, Margin = new Padding(0, 0, 0, 12),
        }, 0, 1);
        layout.Controls.Add(tabs, 0, 2);
        layout.Controls.Add(footer, 0, 3);

        SuspendLayout();
        Controls.Add(layout);
        ResumeLayout(performLayout: true);
    }

    internal void Report(string message) => result.Text = message;

    private TabPage CreateCapturePage(Control[] options)
    {
        var (page, body) = CreatePage("Capture");
        AddSection(body, "After capture");
        AddToggle(body, options[0], "QuickCopySetting",
            "Replace the Windows clipboard with each new screenshot.");
        AddToggle(body, options[1], "QuickSaveSetting",
            "Save each new screenshot automatically to the folder below.");
        AddAction(body, options[2], "QuickFolderSetting", "Save folder",
            "Choosing a folder turns on automatic saving.");
        AddSection(body, "Image output");
        AddToggle(body, options[6], "CopySavedSetting",
            "After Save As or automatic saving, copy the saved version, including any shadow.");
        AddAction(body, options[3], "ExportOptionsSetting", "File format and quality",
            "Choose a format, JPEG quality and whether to add a shadow.");
        AddSection(body, "Capture controls");
        AddAction(body, options[4], "HotkeysSetting", "Keyboard shortcuts",
            "Set capture shortcuts that work when another app is active.");
        AddAction(body, options[5], "HighlightSetting", "Selection outline",
            "Change the outline color when picking a region or window.");
        return page;
    }

    private TabPage CreateWindowsPage(Control[] options)
    {
        var (page, body) = CreatePage("Windows");
        AddSection(body, "Feedback");
        AddAction(body, options[0], "FeedbackSetting", "Notifications and sound",
            "Choose optional tray messages and sounds, or see recent capture activity.");
        AddSection(body, "Windows integration");
        AddAction(body, options[1], "ExplorerMenuSetting", "File Explorer",
            "Add or remove Open in SharpCap for PNG and JPEG files.");
        AddAction(body, options[2], "StartupSetting", "Launch at sign-in",
            "Open SharpCap at sign-in without capturing anything.");
        AddSection(body, "Updates");
        AddAction(body, options[3], "CheckUpdatesSetting", "New versions",
            "Check GitHub Releases. SharpCap never installs updates automatically.");
        return page;
    }

    private static TableLayoutPanel CreateTable(int columns) => new()
    {
        AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Dock = DockStyle.Top,
        ColumnCount = columns, RowCount = 0, GrowStyle = TableLayoutPanelGrowStyle.AddRows,
        Margin = Padding.Empty,
    };

    private static int AddRow(TableLayoutPanel table)
    {
        int row = table.RowCount;
        table.RowCount = row + 1;
        table.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        return row;
    }

    private static (TabPage Page, TableLayoutPanel Body) CreatePage(string title)
    {
        var page = new TabPage(title) { UseVisualStyleBackColor = true };
        var scroll = new Panel { Dock = DockStyle.Fill, AutoScroll = true, TabStop = false };
        var body = CreateTable(columns: 2);
        body.Padding = new Padding(13, 5, 13, 6);
        body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        body.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        scroll.Controls.Add(body);
        page.Controls.Add(scroll);
        return (page, body);
    }

    private void AddSection(TableLayoutPanel body, string title)
    {
        var heading = new Label
        {
            Text = title, Font = sectionFont, AutoSize = true, Margin = new Padding(0, 12, 0, 4),
        };
        body.Controls.Add(heading, 0, AddRow(body));
        body.SetColumnSpan(heading, 2);
    }

    private static void AddToggle(TableLayoutPanel body, Control toggle, string name, string details)
    {
        toggle.Name = name;
        toggle.AccessibleDescription = details;
        toggle.Margin = new Padding(0, 4, 0, 1);
        body.Controls.Add(toggle, 0, AddRow(body));
        body.SetColumnSpan(toggle, 2);

        var caption = new Label { Text = details, AutoSize = true, Margin = new Padding(21, 0, 0, 4) };
        body.Controls.Add(caption, 0, AddRow(body));
        body.SetColumnSpan(caption, 2);
    }

    private static void AddAction(TableLayoutPanel body, Control action, string name, string title, string details)
    {
        action.Name = name;
        action.AccessibleDescription = details;
        action.Anchor = AnchorStyles.Right;
        action.MinimumSize = new Size(130, 27);
        action.Margin = new Padding(8, 3, 0, 4);

        var heading = new Label { Text = title, AutoSize = true, Margin = new Padding(0, 4, 0, 0) };
        var caption = new Label { Text = details, AutoSize = true, Margin = new Padding(0, 0, 0, 4) };
        // Keep a narrow label column readable at the minimum supported dialog width.
        caption.MaximumSize = new Size(260, 0);
        int row = AddRow(body);
        int captionRow = AddRow(body);
        body.Controls.Add(heading, 0, row);
        body.Controls.Add(caption, 0, captionRow);
        body.Controls.Add(action, 1, row);
        body.SetRowSpan(action, 2);
    }

    private static void ConstrainWidth(Label label, int available)
    {
        int width = Math.Max(1, available);
        if (label.MaximumSize.Width != width)
            label.MaximumSize = new Size(width, 0);
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing)
        {
            sectionFont.Dispose();
            headingFont.Dispose();
        }
    }
}
