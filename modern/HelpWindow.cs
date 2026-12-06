namespace SharpCap;

internal sealed class HelpWindow : Form
{
    internal HelpWindow()
    {
        Text = "SharpCap Help";
        AutoScaleDimensions = new SizeF(96, 96);
        AutoScaleMode = AutoScaleMode.Dpi;
        ClientSize = new Size(540, 430);
        MinimumSize = new Size(380, 300);
        StartPosition = FormStartPosition.CenterParent;
        ShowInTaskbar = false;
        MinimizeBox = false;

        var guide = new RichTextBox
        {
            Name = "QuickGuideText",
            AccessibleName = "SharpCap quick guide",
            AccessibleDescription = "Read-only help. Use the arrow keys or Page Up and Page Down to read.",
            Dock = DockStyle.Fill,
            BackColor = SystemColors.Window,
            ForeColor = SystemColors.WindowText,
            DetectUrls = false,
            ScrollBars = RichTextBoxScrollBars.Vertical,
            WordWrap = true,
            Margin = new Padding(0, 0, 0, 10)
        };
        WriteGuide(guide);
        guide.ReadOnly = true;

        var close = new Button
        {
            Text = "&Close",
            AutoSize = true,
            MinimumSize = new Size(84, 30),
            Anchor = AnchorStyles.Right,
            Margin = Padding.Empty,
            DialogResult = DialogResult.OK
        };
        CancelButton = close;

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 2,
            Padding = new Padding(12)
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.Controls.Add(guide, 0, 0);
        layout.Controls.Add(close, 0, 1);
        Controls.Add(layout);
        ActiveControl = guide;
    }

    private static void WriteGuide(RichTextBox guide)
    {
        using var title = new Font(guide.Font.FontFamily, guide.Font.SizeInPoints + 5, FontStyle.Bold);
        using var heading = new Font(guide.Font, FontStyle.Bold);

        void Append(string text, Font font)
        {
            guide.Select(guide.TextLength, 0);
            guide.SelectionFont = font;
            guide.SelectedText = text;
        }

        void Section(string name, string text)
        {
            Append(name + "\n", heading);
            Append(text + "\n\n", guide.Font);
        }

        Append("SharpCap quick guide\n\n", title);
        Section("1. Capture something",
            "Use Capture full screen to grab your primary display. Use Capture region to drag a rectangle or click a highlighted window. Press Esc or right-click to cancel.");
        Section("2. Preview, copy or save",
            "The Preview tab opens after a capture. Copy image puts it on the clipboard, and Save as saves a file. You can also paste a clipboard image, open a local PNG or JPEG, or drop it onto the window.");
        Section("3. Make repeated captures quicker",
            "By default, SharpCap saves new captures to Pictures → SharpCap and copies the saved image to the clipboard. Change the folder or turn off either action in Settings → Capture. Copy saved image also applies to Save As. SharpCap requests a Windows notification for saved images by default; change that in Settings → Windows. Windows may suppress the banner when Do Not Disturb is on.");
        Section("4. Set up keyboard shortcuts",
            "Fresh installs use Print Screen for a region and Ctrl+Shift+F9 for the primary screen. SharpCap tries Ctrl+Shift+F10 for region capture if Print Screen is unavailable. Use Settings → Capture → Hotkeys to change or disable them. They also work from the tray.");
        Section("5. Find a screenshot you saved",
            "Open Gallery or press Ctrl+G. It starts in your last local save folder, or the automatic save folder if you haven't saved anything yet. Choose another folder to browse it without changing where captures are saved.");
        Section("6. Share only when you choose",
            "Captures stay on your PC by default. To share the current preview, choose Upload, enter a compatible HTTPS endpoint you trust, and confirm the upload. No service is selected by default.");
        guide.Select(0, 0);
        guide.ScrollToCaret();
    }
}
