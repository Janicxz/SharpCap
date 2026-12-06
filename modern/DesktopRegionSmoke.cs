using System.Runtime.InteropServices;

namespace SharpCap;

internal static class DesktopRegionSmoke
{
    internal static void Verify()
    {
        var left = new Rectangle(-1920, -180, 1920, 1080);
        var primary = new Rectangle(0, 0, 2560, 1440);
        var desktop = new DesktopRegion([left, primary]);
        var wide = new Rectangle(-120, 80, 320, 260);
        var front = new Rectangle(-10, 90, 120, 120);
        var bounds = desktop.Bounds;
        Check(bounds == new Rectangle(-1920, -180, 4480, 1620), "Virtual desktop union changed.");
        Check(desktop.ToSnapshot(left) == new Rectangle(0, 0, 1920, 1080), "Negative-origin mapping changed.");
        Check(desktop.ToSnapshot(new Rectangle(-2500, -200, 700, 90)) == new Rectangle(0, 0, 120, 70),
            "An off-screen window must be clipped before mapping.");
        Check(desktop.WindowAt(new Point(4, 104), [front, wide]) == desktop.ToSnapshot(front),
            "Window selection must prefer the frontmost target.");
        Check(desktop.WindowAt(new Point(4, -10), [new Rectangle(-50, -50, 90, 120)]).IsEmpty,
            "Monitor gaps must not select windows.");
        var normalDrag = desktop.DragBetween(new Point(-40, 100), new Point(50, 160));
        Check(normalDrag == desktop.DragBetween(new Point(50, 160), new Point(-40, 100)) &&
            normalDrag == new Rectangle(1880, 280, 90, 60), "Reverse cross-monitor drag mapped incorrectly.");

        // Dispatch only to this synthetic window, not to the mouse or desktop.
        using var sample = new Bitmap(400, 300);
        var testBounds = new Rectangle(0, 0, sample.Width, sample.Height);
        using var picker = new RegionPicker(sample, new DesktopRegion([testBounds]), [testBounds], Color.Gold);
        _ = SendMessage(picker.Handle, 0x0204, IntPtr.Zero, IntPtr.Zero); // WM_RBUTTONDOWN
        Check(picker.DialogResult == DialogResult.Cancel && picker.Selection.IsEmpty,
            "Right-click must cancel without creating a capture.");

        string testFolder = Path.Combine(Path.GetTempPath(), $"SharpCap-highlight-{Guid.NewGuid():N}");
        string pref = Path.Combine(testFolder, "region-accent.txt");
        try
        {
            Check(RegionAccent.Load(pref).ToArgb() == RegionAccent.Default.ToArgb(), "Missing preference did not default.");
            RegionAccent.Save(pref, Color.MediumSpringGreen);
            Check(RegionAccent.Load(pref).ToArgb() == Color.MediumSpringGreen.ToArgb(), "Accent preference did not round-trip.");
            File.WriteAllText(pref, "broken");
            Check(RegionAccent.Load(pref).ToArgb() == RegionAccent.Default.ToArgb(), "Invalid preference did not default.");
        }
        finally
        {
            if (File.Exists(pref)) File.Delete(pref);
            if (Directory.Exists(testFolder)) Directory.Delete(testFolder);
        }
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidDataException(message);
    }

    [DllImport("user32.dll", EntryPoint = "SendMessageW")]
    private static extern IntPtr SendMessage(IntPtr hwnd, uint message, IntPtr wParam, IntPtr lParam);
}
