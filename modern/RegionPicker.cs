namespace SharpCap;

internal sealed class RegionPicker : Form
{
    private readonly Bitmap screenshot;
    private readonly DesktopRegion desktop;
    private readonly IReadOnlyList<Rectangle> windows;
    private readonly Color accent;
    private Point? start;
    private Point end;
    private bool dragging;
    internal Rectangle Selection { get; private set; }
    internal bool LayoutMismatch { get; private set; }

    internal RegionPicker(Bitmap screenshot, DesktopRegion desktop, IReadOnlyList<Rectangle> windows, Color accent)
    {
        this.screenshot = screenshot;
        this.desktop = desktop;
        this.windows = windows;
        this.accent = accent;
        end = Cursor.Position;
        Text = "SharpCap region selection";
        AccessibleDescription = "Click a highlighted window or drag a region. Press Escape or right-click to cancel.";
        AutoScaleMode = AutoScaleMode.None;
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        Bounds = desktop.Bounds;
        ShowInTaskbar = false;
        TopMost = true;
        DoubleBuffered = true;
        KeyPreview = true;
        Cursor = Cursors.Cross;
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        Bounds = desktop.Bounds;
        VerifyLayout();
    }

    private bool VerifyLayout()
    {
        if (ClientSize == desktop.Bounds.Size && PointToScreen(Point.Empty) == desktop.Bounds.Location)
            return true;
        LayoutMismatch = true;
        Cancel();
        return false;
    }

    protected override void OnDpiChanged(DpiChangedEventArgs e)
    {
        base.OnDpiChanged(e);
        // A single borderless window owns the physical-pixel snapshot. Windows
        // may suggest logical resize on a DPI transition; never rescale the canvas.
        e.Cancel = true;
        Bounds = desktop.Bounds;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.DrawImageUnscaled(screenshot, Point.Empty);
        using var shade = new SolidBrush(Color.FromArgb(112, Color.Black));
        e.Graphics.FillRectangle(shade, ClientRectangle);
        Rectangle area = dragging && start is Point anchor
            ? desktop.DragBetween(anchor, end)
            : desktop.WindowAt(end, windows);
        if (area.Width > 1 && area.Height > 1)
        {
            e.Graphics.DrawImage(screenshot, area, area, GraphicsUnit.Pixel);
            using var pen = new Pen(accent, 2);
            e.Graphics.DrawRectangle(pen, area.X, area.Y, area.Width - 1, area.Height - 1);
        }

        if (start is null && area.IsEmpty)
        {
            const string text = "Click a window or drag an area. Esc / right-click cancels.";
            Size size = TextRenderer.MeasureText(text, Font);
            Point hint = PointToClient(end);
            hint.X = Math.Clamp(hint.X + 14, 0, Math.Max(0, ClientSize.Width - size.Width - 14));
            hint.Y = Math.Clamp(hint.Y + 20, 0, Math.Max(0, ClientSize.Height - size.Height - 8));
            e.Graphics.FillRectangle(Brushes.Black, hint.X, hint.Y, size.Width + 12, size.Height + 8);
            TextRenderer.DrawText(e.Graphics, text, Font, new Point(hint.X + 6, hint.Y + 4), Color.White);
        }
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Right)
        {
            Cancel();
            return;
        }
        if (e.Button != MouseButtons.Left) return;
        start = end = PointToScreen(e.Location);
        dragging = false;
        Capture = true;
        Invalidate();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        end = PointToScreen(e.Location);
        if (start is Point anchor)
            dragging |= OutsideClickThreshold(anchor, end);
        Invalidate();
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left || start is not Point anchor || !VerifyLayout()) return;
        end = PointToScreen(e.Location);
        dragging |= OutsideClickThreshold(anchor, end);
        Capture = false;
        start = null;
        Selection = dragging ? desktop.DragBetween(anchor, end) : desktop.WindowAt(anchor, windows);
        dragging = false;
        if (Selection is { Width: > 1, Height: > 1 })
            DialogResult = DialogResult.OK;
        else
            Invalidate();
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData != Keys.Escape) return base.ProcessCmdKey(ref msg, keyData);
        Cancel();
        return true;
    }

    private void Cancel()
    {
        Capture = false;
        Selection = Rectangle.Empty;
        DialogResult = DialogResult.Cancel;
    }

    private static bool OutsideClickThreshold(Point start, Point end) =>
        Math.Abs(start.X - end.X) >= 4 || Math.Abs(start.Y - end.Y) >= 4;
}
