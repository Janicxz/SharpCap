using W = System.Windows;
using C = System.Windows.Controls;

namespace SharpCap;

internal static class WpfSmoke
{
    internal static void Run()
    {
        WindowsFormsSynchronizationContext.AutoInstall = false;
        var app = new W.Application { ShutdownMode = W.ShutdownMode.OnExplicitShutdown };
        using var controller = new CaptureForm(enableTray: false, loadSettings: false);
        var shell = new WpfShell(controller, trayEnabled: false);
        Exception? error = null;
        shell.Loaded += (_, _) => shell.Dispatcher.BeginInvoke(new Action(() =>
        {
            try
            {
                controller.AttachShell(shell, activateDesktopFeatures: false);
                shell.UpdateLayout();
                foreach (string name in new[] { "RegionButton", "ScreenButton", "OpenButton", "PasteButton", "GalleryButton", "SettingsButton" })
                {
                    if (shell.FindName(name) is not C.Button { IsVisible: true, IsEnabled: true, ActualWidth: > 75,
                        ActualHeight: > 24 } button)
                        throw new InvalidDataException($"WPF command {name} is missing, hidden, or clipped.");
                    var point = button.TranslatePoint(new W.Point(0, 0), shell);
                    if (point.X < 0 || point.Y < 0 || point.X + button.ActualWidth > shell.ActualWidth ||
                        point.Y + button.ActualHeight > shell.ActualHeight)
                        throw new InvalidDataException($"WPF command {name} is outside the window.");
                }

                bool settingsVisible = false;
                shell.Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (shell.OwnedDialog is not WpfSettings settings) return;
                    settingsVisible = settings.IsVisible;
                    settings.Close();
                }), W.Threading.DispatcherPriority.ApplicationIdle);
                controller.WpfSettings();
                if (!settingsVisible) throw new InvalidDataException("WPF Settings did not open.");

                using var fixture = new System.Drawing.Bitmap(30, 20);
                controller.SetPreview((System.Drawing.Bitmap)fixture.Clone());
                if (shell.FindName("PreviewImage") is not C.Image { IsVisible: true, Source: W.Media.Imaging.BitmapSource { PixelWidth: 30, PixelHeight: 20 } } ||
                    shell.FindName("SaveButton") is not C.Button { IsEnabled: true })
                    throw new InvalidDataException("WPF preview did not display the fixture and enable output actions.");
            }
            catch (Exception ex) { error = ex; }
            finally { shell.Close(); app.Shutdown(); }
        }), W.Threading.DispatcherPriority.ApplicationIdle);
        app.Run(shell);
        if (error is not null) throw new InvalidDataException("WPF shell verification failed.", error);
    }
}
