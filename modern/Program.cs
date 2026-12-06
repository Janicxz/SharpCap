namespace SharpCap;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        bool smoke = args is ["--smoke-test"];
        bool desktopSmoke = args is ["--desktop-smoke-test"];
        bool quickSmoke = args is ["--quick-capture-smoke-test"];
        try
        {
            Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            if (smoke)
            {
                Smoke.Run();
                Console.WriteLine("SharpCap smoke: PASS (PNG round trip, crop, capture workflow, hotkey lifecycle and WinForms handle)");
                return 0;
            }
            if (desktopSmoke)
            {
                DesktopSmoke.Run();
                Console.WriteLine("SharpCap desktop smoke: PASS (visible fixture captured with CopyFromScreen and verified after PNG round trip)");
                return 0;
            }

            if (quickSmoke)
            {
                QuickCaptureSmoke.Run();
                Console.WriteLine("SharpCap quick capture smoke: PASS (real clipboard, PNG save, settings and failure isolation)");
                return 0;
            }

            string? openPath = args is ["--open", var path] && !string.IsNullOrWhiteSpace(path) ? path : null;
            if (args.Length != 0 && openPath is null)
            {
                const string usage = "Usage: SharpCap.exe --open \"path to a PNG or JPEG\"";
                Console.Error.WriteLine(usage);
                MessageBox.Show(usage, "SharpCap", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return 2;
            }

            var form = new CaptureForm();
            if (openPath is not null)
                form.TryImportImage(openPath);
            Application.Run(form);
            return 0;
        }
        catch (Exception ex) when (smoke || desktopSmoke || quickSmoke)
        {
            Console.Error.WriteLine($"SharpCap {(desktopSmoke ? "desktop smoke" : quickSmoke ? "quick capture smoke" : "smoke")}: FAIL ({ex})");
            return 1;
        }
    }
}
