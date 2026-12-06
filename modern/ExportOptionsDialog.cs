namespace SharpCap;

internal sealed class ExportOptionsDialog : Form
{
    private readonly ComboBox format = new() { DropDownStyle = ComboBoxStyle.DropDownList, AccessibleName = "Output format" };
    private readonly NumericUpDown quality = new() { Minimum = 1, Maximum = 100, AccessibleName = "JPEG quality" };
    private readonly CheckBox shadow = new() { Text = "Add drop shadow to saved images", AutoSize = true };

    internal ExportOptionsDialog(ImageExportOptions options)
    {
        options = options.Normalized();
        Text = "SharpCap save options";
        AutoScaleMode = AutoScaleMode.Dpi;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterParent;
        MaximizeBox = MinimizeBox = ShowInTaskbar = false;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        AutoSize = true;

        var table = new TableLayoutPanel { ColumnCount = 2, AutoSize = true, Padding = new Padding(12), Dock = DockStyle.Fill };
        table.Controls.Add(new Label { Text = "&Format", AutoSize = true, Anchor = AnchorStyles.Left }, 0, 0);
        table.Controls.Add(format, 1, 0);
        table.Controls.Add(new Label { Text = "&JPEG quality (1–100)", AutoSize = true, Anchor = AnchorStyles.Left }, 0, 1);
        table.Controls.Add(quality, 1, 1);
        table.Controls.Add(shadow, 0, 2);
        table.SetColumnSpan(shadow, 2);
        var buttons = new FlowLayoutPanel { AutoSize = true, Anchor = AnchorStyles.Right };
        var ok = new Button { Text = "OK", DialogResult = DialogResult.OK };
        var cancel = new Button { Text = "Cancel", DialogResult = DialogResult.Cancel };
        buttons.Controls.AddRange([ok, cancel]);
        table.Controls.Add(buttons, 0, 3);
        table.SetColumnSpan(buttons, 2);
        Controls.Add(table);
        AcceptButton = ok;
        CancelButton = cancel;

        format.Items.AddRange(["PNG (lossless)", "JPEG"]);
        format.SelectedIndex = options.Format == ExportFormat.Jpeg ? 1 : 0;
        quality.Value = options.JpegQuality;
        quality.Enabled = format.SelectedIndex == 1;
        shadow.Checked = options.DropShadow;
        format.SelectedIndexChanged += (_, _) => quality.Enabled = format.SelectedIndex == 1;
    }

    internal ImageExportOptions SelectedOptions => new(
        format.SelectedIndex == 1 ? ExportFormat.Jpeg : ExportFormat.Png, (int)quality.Value, shadow.Checked);
}
