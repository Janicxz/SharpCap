using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace SharpCap;

/// <summary>Maps physical virtual-desktop pixels to a snapshot with a zero-based origin.</summary>
internal sealed class DesktopRegion
{
    private readonly Rectangle[] displays;
    internal Rectangle Bounds { get; }

    internal DesktopRegion(IEnumerable<Rectangle> displayBounds)
    {
        displays = displayBounds.Where(b => b.Width > 0 && b.Height > 0).ToArray();
        if (displays.Length == 0)
            throw new InvalidOperationException("No display is available.");

        var union = displays.Aggregate(Rectangle.Union);
        // Keep a malformed or very large layout from attempting an unbounded allocation.
        if (union.Width <= 0 || union.Height <= 0 || (long)union.Width * union.Height > 100_000_000)
            throw new InvalidOperationException("The combined display area is too large to capture.");
        Bounds = union;
    }

    internal Rectangle ToSnapshot(Rectangle screen)
    {
        var clipped = Rectangle.Intersect(Bounds, screen);
        if (clipped.Width <= 0 || clipped.Height <= 0) return Rectangle.Empty;
        clipped.Offset(-Bounds.X, -Bounds.Y);
        return clipped;
    }

    internal Rectangle WindowAt(Point screenPoint, IEnumerable<Rectangle> windowsInFrontOrder)
    {
        if (!displays.Any(display => display.Contains(screenPoint)))
            return Rectangle.Empty;
        foreach (var window in windowsInFrontOrder)
            if (window.Contains(screenPoint))
                return ToSnapshot(window);
        return Rectangle.Empty;
    }

    internal Rectangle DragBetween(Point a, Point b) => ToSnapshot(Rectangle.FromLTRB(
        Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Max(a.X, b.X), Math.Max(a.Y, b.Y)));

    internal Bitmap Capture()
    {
        var bitmap = new Bitmap(Bounds.Width, Bounds.Height, PixelFormat.Format24bppRgb);
        try
        {
            using var graphics = Graphics.FromImage(bitmap);
            graphics.Clear(Color.Black);
            // Copy actual display rectangles, not the dead space of an irregular layout.
            foreach (var display in displays)
                graphics.CopyFromScreen(display.Location, ToSnapshot(display).Location, display.Size);
            return bitmap;
        }
        catch
        {
            bitmap.Dispose();
            throw;
        }
    }

    internal static Bitmap? Select(Color accent)
    {
        var desktop = new DesktopRegion(Screen.AllScreens.Select(screen => screen.Bounds));
        var workflow = new CaptureWorkflow(_ => desktop.Capture());
        return workflow.AcquireRegion(desktop.Bounds, frame =>
        {
            // Snapshot candidate windows before showing our topmost selection overlay.
            var windows = WindowTargets.Snapshot(desktop.Bounds);
            using var picker = new RegionPicker(frame, desktop, windows, accent);
            DialogResult result = picker.ShowDialog();
            if (picker.LayoutMismatch)
                throw new InvalidOperationException("The display layout changed or could not be mapped. Try capturing again.");
            return result == DialogResult.OK ? picker.Selection : null;
        });
    }
}

internal static class WindowTargets
{
    private const uint NextWindow = 2;
    private const int ExtendedFrameBounds = 9;
    private const int Cloaked = 14;

    internal static IReadOnlyList<Rectangle> Snapshot(Rectangle desktop)
    {
        var result = new List<Rectangle>();
        var seen = new HashSet<IntPtr>();
        int ownProcess = Environment.ProcessId;
        // Walk from front to back so a click in an overlap chooses the frontmost window.
        // Seen handles and a finite cap protect against concurrent window-order changes.
        for (var hwnd = GetTopWindow(IntPtr.Zero);
             hwnd != IntPtr.Zero && seen.Count < 4096 && seen.Add(hwnd);
             hwnd = GetWindow(hwnd, NextWindow))
        {
            if (hwnd == GetShellWindow() || hwnd == GetDesktopWindow() ||
                !IsWindowVisible(hwnd) || IsIconic(hwnd) ||
                GetWindowThreadProcessId(hwnd, out uint pid) == 0 || pid == (uint)ownProcess)
                continue;
            if (DwmGetWindowAttribute(hwnd, Cloaked, out int cloaked, sizeof(int)) == 0 && cloaked != 0)
                continue;
            // DWM frame bounds are physical pixels. The fallback runs in this
            // application's PerMonitorV2 context and therefore uses physical pixels too.
            if (DwmGetWindowAttribute(hwnd, ExtendedFrameBounds, out Rect bounds, Marshal.SizeOf<Rect>()) != 0 &&
                !GetWindowRect(hwnd, out bounds))
                continue;
            var rectangle = Rectangle.FromLTRB(bounds.Left, bounds.Top, bounds.Right, bounds.Bottom);
            if (rectangle.Width > 1 && rectangle.Height > 1 && desktop.IntersectsWith(rectangle))
                result.Add(rectangle);
        }
        return result;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll")] private static extern IntPtr GetTopWindow(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern IntPtr GetWindow(IntPtr hwnd, uint command);
    [DllImport("user32.dll")] private static extern IntPtr GetShellWindow();
    [DllImport("user32.dll")] private static extern IntPtr GetDesktopWindow();
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint process);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hwnd, out Rect rectangle);
    [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(IntPtr hwnd, int attribute, out Rect value, int size);
    [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(IntPtr hwnd, int attribute, out int value, int size);
}
