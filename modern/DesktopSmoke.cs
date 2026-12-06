using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using Timer = System.Windows.Forms.Timer;

namespace SharpCap;

internal static class DesktopSmoke
{
    // Only the interior of this 240 × 180 fixture is sampled, not the surrounding desktop.
    private static readonly Size FixtureSize = new(240, 180);
    private static readonly Rectangle SampleArea = new(74, 59, 92, 62);
    private static readonly Rectangle Marker = new(109, 80, 22, 20);
    private static readonly Color LeftBand = Color.FromArgb(224, 36, 76);
    private static readonly Color RightBand = Color.FromArgb(36, 112, 224);
    private static readonly Color Center = Color.FromArgb(244, 224, 36);

    public static void Run()
    {
        if (!Environment.UserInteractive)
            throw new InvalidOperationException("The desktop smoke test requires an interactive Windows desktop.");

        var display = Screen.PrimaryScreen ?? throw new InvalidOperationException("No primary display is available.");
        Rectangle available = display.WorkingArea;
        if (available.Width < FixtureSize.Width || available.Height < FixtureSize.Height)
            throw new InvalidOperationException("The Windows desktop is too small to display the smoke fixture.");

        using var fixture = new FixtureForm(new Point(
            available.X + (available.Width - FixtureSize.Width) / 2,
            available.Y + (available.Height - FixtureSize.Height) / 2));
        using var timer = new Timer { Interval = 125 };
        int attempts = 0;
        bool passed = false;
        Exception? failure = null;

        fixture.Shown += (_, _) =>
        {
            fixture.Refresh();
            timer.Start();
        };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            try
            {
                Rectangle sampleBounds = fixture.RectangleToScreen(SampleArea);
                if (!fixture.ClientRectangle.Contains(SampleArea) || sampleBounds.Size != SampleArea.Size ||
                    !display.Bounds.Contains(sampleBounds))
                    throw new InvalidOperationException($"The fixture could not be positioned entirely inside the primary display (client={fixture.ClientSize}, sample={sampleBounds.Size}, display={display.Bounds.Size}).");

                if (FixtureCovers(fixture, sampleBounds))
                {
                    using Bitmap captured = new CaptureWorkflow(CaptureImage.PrimaryScreen).AcquireScreen(sampleBounds);
                    if (MatchesFixture(captured))
                    {
                        // Do not write, log or return sampled pixels unless ALL of them match.
                        VerifyPngRoundTrip(captured);
                        passed = true;
                        fixture.Close();
                        return;
                    }
                }

                if (++attempts >= 16)
                    throw new InvalidOperationException("The visible fixture did not produce the expected pixels. The Windows session may be locked, noninteractive, or obscured.");

                timer.Start();
            }
            catch (Exception ex)
            {
                failure = ex;
                fixture.Close();
            }
        };

        Application.Run(fixture);
        if (failure is not null)
            throw new InvalidOperationException("Could not verify the Windows desktop capture path.", failure);
        if (!passed)
            throw new InvalidOperationException("The fixture closed before desktop capture could be verified.");
    }

    private static bool FixtureCovers(Form fixture, Rectangle bounds) =>
        WindowFromPoint(bounds.Location) == fixture.Handle &&
        WindowFromPoint(new Point(bounds.Right - 1, bounds.Top)) == fixture.Handle &&
        WindowFromPoint(new Point(bounds.Left, bounds.Bottom - 1)) == fixture.Handle &&
        WindowFromPoint(new Point(bounds.Right - 1, bounds.Bottom - 1)) == fixture.Handle &&
        WindowFromPoint(new Point(bounds.X + bounds.Width / 2, bounds.Y + bounds.Height / 2)) == fixture.Handle;

    private static bool MatchesFixture(Bitmap image)
    {
        if (image.Size != SampleArea.Size) return false;
        for (int y = 0; y < image.Height; y++)
        for (int x = 0; x < image.Width; x++)
        {
            var p = new Point(SampleArea.X + x, SampleArea.Y + y);
            Color expected = Marker.Contains(p) ? Center : p.X < FixtureSize.Width / 2 ? LeftBand : RightBand;
            if (image.GetPixel(x, y).ToArgb() != expected.ToArgb())
                return false;
        }
        return true;
    }

    private static void VerifyPngRoundTrip(Bitmap captured)
    {
        string path = Path.Combine(Path.GetTempPath(), $"SharpCap-desktop-fixture-{Guid.NewGuid():N}.png");
        try
        {
            CaptureImage.SavePng(captured, path);
            using var decoded = new Bitmap(path);
            if (decoded.RawFormat.Guid != ImageFormat.Png.Guid || !MatchesFixture(decoded))
                throw new InvalidDataException("The verified fixture did not survive the PNG save/reopen round trip.");
        }
        finally
        {
            File.Delete(path);
        }
    }

    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern IntPtr WindowFromPoint(Point point);

    private sealed class FixtureForm : Form
    {
        public FixtureForm(Point start)
        {
            Text = "SharpCap test fixture";
            AccessibleDescription = "Temporary synthetic color chart for the desktop capture smoke test.";
            AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            TopMost = true;
            ShowInTaskbar = false;
            DoubleBuffered = true;
            ClientSize = FixtureSize;
            Location = start;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(LeftBand);
            using var right = new SolidBrush(RightBand);
            using var center = new SolidBrush(Center);
            e.Graphics.FillRectangle(right, FixtureSize.Width / 2, 0, FixtureSize.Width / 2, FixtureSize.Height);
            e.Graphics.FillRectangle(center, Marker);
        }
    }
}
