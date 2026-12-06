namespace SharpCap;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        bool smoke = args is ["--smoke-test"];
        bool desktopSmoke = args is ["--desktop-smoke-test"];
        bool quickSmoke = args is ["--quick-capture-smoke-test"];
        bool wpfSmoke = args is ["--wpf-smoke-test"];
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

            if (wpfSmoke)
            {
                WpfSmoke.Run();
                Console.WriteLine("SharpCap WPF smoke: PASS (native shell, visible commands, preview and settings)");
                return 0;
            }

            bool legacy = args.Length > 0 && args[0] == "--winforms";
            if (legacy) args = args[1..];
            string? openPath = args is ["--open", var path] && !string.IsNullOrWhiteSpace(path) ? path : null;
            bool startup = args is ["--startup"];
            if (args.Length != 0 && openPath is null && !startup)
            {
                const string usage = "Usage: SharpCap.exe --open \"path to a PNG or JPEG\"";
                Console.Error.WriteLine(usage);
                MessageBox.Show(usage, "SharpCap", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return 2;
            }

            return RunApplication(openPath, startup, legacy);
        }
        catch (Exception ex) when (smoke || desktopSmoke || quickSmoke || wpfSmoke)
        {
            Console.Error.WriteLine($"SharpCap {(desktopSmoke ? "desktop smoke" : quickSmoke ? "quick capture smoke" : wpfSmoke ? "WPF smoke" : "smoke")}: FAIL ({ex})");
            return 1;
        }
    }

    private static int RunApplication(string? openPath, bool startup, bool legacy)
    {
        try
        {
            string instanceName = ImageOpenPipe.InstanceName();
            using var instance = new Mutex(initiallyOwned: true, "Local\\" + instanceName, out bool firstInstance);
            if (!firstInstance)
            {
                if (startup) return 0;
                if (openPath is null)
                    return ShowOpenError("SharpCap is already open. Use its taskbar or tray icon.");

                string fullPath = Path.GetFullPath(openPath);
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
                ImageOpenResponse result = ImageOpenPipe.ForwardAsync(instanceName, fullPath, timeout.Token)
                    .GetAwaiter().GetResult();
                return result switch
                {
                    ImageOpenResponse.Opened => 0,
                    ImageOpenResponse.Busy => ShowOpenError("SharpCap is busy capturing. Try opening the file again afterward."),
                    _ => ShowOpenError("SharpCap could not open that file. Choose one local PNG or JPEG and try again."),
                };
            }

            ImageOpenPipe? server = null;
            try
            {
                if (!legacy)
                {
                    WindowsFormsSynchronizationContext.AutoInstall = false;
                    var app = new System.Windows.Application { ShutdownMode = System.Windows.ShutdownMode.OnMainWindowClose };
                    using var controller = new CaptureForm();
                    var shell = new WpfShell(controller);
                    shell.Loaded += (_, _) =>
                    {
                        if (server is not null) return;
                        controller.AttachShell(shell, activateDesktopFeatures: true);
                        server = new ImageOpenPipe(instanceName, controller.OpenForwardedImageAsync);
                        if (openPath is not null) controller.TryImportImage(openPath);
                    };
                    return app.Run(shell);
                }

                using var form = new CaptureForm();
                form.Shown += (_, _) => server ??= new ImageOpenPipe(instanceName, form.OpenForwardedImageAsync);
                if (openPath is not null)
                    form.TryImportImage(openPath);
                Application.Run(form);
                return 0;
            }
            finally
            {
                server?.Dispose();
                instance.ReleaseMutex();
            }
        }
        catch (Exception ex) when (ex is IOException or TimeoutException or OperationCanceledException or UnauthorizedAccessException)
        {
            return ShowOpenError("SharpCap could not reach its running window. Make sure both launches use the same Windows account and permission level, then try again.");
        }
        catch (ArgumentException)
        {
            return ShowOpenError("The image path is invalid.");
        }
    }

    private static int ShowOpenError(string message)
    {
        Console.Error.WriteLine(message);
        MessageBox.Show(message, "SharpCap", MessageBoxButtons.OK, MessageBoxIcon.Information);
        return 2;
    }

}
