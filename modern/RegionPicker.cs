namespace SharpCap;

internal sealed class RegionPicker : Form
{
    private readonly Bitmap screenshot;
    private Point? start;
    private Point end;
    internal Rectangle Selection { get; private set; }

    internal RegionPicker(Bitmap screenshot, Rectangle bounds)
    {
        this.screenshot = screenshot;
        Text = "SharpCap region selection";
        AccessibleDescription = "Drag a rectangle to capture it. Press Escape to cancel.";
        AutoScaleMode = AutoScaleMode.None;
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        Bounds = bounds;
        ShowInTaskbar = false;
        TopMost = true;
        DoubleBuffered = true;
        KeyPreview = true;
        Cursor = Cursors.Cross;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.DrawImageUnscaled(screenshot, Point.Empty);
        using var shade = new SolidBrush(Color.FromArgb(112, Color.Black));
        e.Graphics.FillRectangle(shade, ClientRectangle);
        if (start is Point anchor)
        {
            Rectangle area = SelectionBetween(anchor, end);
            if (area.Width > 0 && area.Height > 0)
            {
                e.Graphics.DrawImage(screenshot, area, area, GraphicsUnit.Pixel);
                using var pen = new Pen(Color.Gold, 2);
                e.Graphics.DrawRectangle(pen, area);
            }
        }
        else
        {
            const string text = "Drag to select a region. Press Esc to cancel.";
            var size = TextRenderer.MeasureText(text, Font);
            e.Graphics.FillRectangle(Brushes.Black, 14, 14, size.Width + 12, size.Height + 8);
            TextRenderer.DrawText(e.Graphics, text, Font, new Point(20, 18), Color.White);
        }
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left) return;
        start = end = e.Location;
        Capture = true;
        Invalidate();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (start is null) return;
        end = e.Location;
        Invalidate();
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left || start is not Point anchor) return;
        Capture = false;
        start = null;
        Selection = SelectionBetween(anchor, e.Location);
        if (Selection is { Width: > 1, Height: > 1 })
            DialogResult = DialogResult.OK;
        else
            Invalidate();
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData != Keys.Escape) return base.ProcessCmdKey(ref msg, keyData);
        DialogResult = DialogResult.Cancel;
        return true;
    }

    private Rectangle SelectionBetween(Point a, Point b) => Rectangle.Intersect(
        Rectangle.FromLTRB(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Max(a.X, b.X), Math.Max(a.Y, b.Y)),
        new Rectangle(Point.Empty, screenshot.Size));
}
