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
        shell.Loaded += (_, _) => shell.Dispatcher.BeginInvoke(new Action(async () =>
        {
            try
            {
                controller.AttachShell(shell, activateDesktopFeatures: false);
                shell.Width = shell.MinWidth;
                shell.Height = shell.MinHeight;
                shell.UpdateLayout();
                foreach (string name in new[] { "RegionButton", "ScreenButton", "GalleryButton", "SettingsButton" })
                {
                    if (shell.FindName(name) is not C.Button { IsVisible: true, IsEnabled: true, ActualWidth: > 75,
                        ActualHeight: > 24 } button)
                        throw new InvalidDataException($"WPF command {name} is missing, hidden, or clipped.");
                    var point = button.TranslatePoint(new W.Point(0, 0), shell);
                    if (point.X < 0 || point.Y < 0 || point.X + button.ActualWidth > shell.ActualWidth ||
                        point.Y + button.ActualHeight > shell.ActualHeight)
                        throw new InvalidDataException($"WPF command {name} is outside the window.");
                }

                if (shell.FindName("Brand") is not null || shell.FindName("OpenButton") is not null ||
                    shell.FindName("PasteButton") is not null ||
                    shell.FindName("MenuOpen") is not C.MenuItem { IsEnabled: true } ||
                    shell.FindName("MenuPaste") is not C.MenuItem { IsEnabled: true })
                    throw new InvalidDataException("The capture panel duplicated an action reserved for the menu.");

                bool settingsVisible = false;
                _ = shell.Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (shell.OwnedDialog is not WpfSettings settings) return;
                    settingsVisible = settings.IsVisible && settings.Content is C.DockPanel dock &&
                        dock.Children.OfType<C.TabControl>().Any(tabs =>
                            tabs.Items.OfType<C.TabItem>().Select(tab => tab.Header as string)
                                .SequenceEqual(["Capture", "Output", "Hotkeys", "Windows"]));
                    settings.Close();
                }), W.Threading.DispatcherPriority.ApplicationIdle);
                controller.WpfSettings();
                if (!settingsVisible) throw new InvalidDataException("WPF Settings did not open.");

                using var fixture = new System.Drawing.Bitmap(30, 20);
                string temp = Path.Combine(Path.GetTempPath(), $"SharpCap-wpf-{Guid.NewGuid():N}.png");
                try
                {
                    CaptureImage.SavePng(fixture, temp);
                    using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(4));
                    var forwarded = await Task.Run(() => controller.OpenForwardedImageAsync(temp, timeout.Token));
                    if (forwarded != ImageOpenResponse.Opened)
                        throw new InvalidDataException("WPF did not accept the same-session forwarded image.");
                }
                finally { File.Delete(temp); }
                VerifyGallery(shell, fixture);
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

    private static void VerifyGallery(WpfShell shell, System.Drawing.Bitmap fixture)
    {
        string folder = Path.Combine(Path.GetTempPath(), $"SharpCap-wpf-gallery-{Guid.NewGuid():N}");
        Directory.CreateDirectory(folder);
        var timer = new W.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(75) };
        bool opened = false;
        int ticks = 0;
        try
        {
            CaptureImage.SavePng(fixture, Path.Combine(folder, "saved screenshot.png"));
            timer.Tick += (_, _) =>
            {
                if (shell.OwnedDialog is not WpfGallery gallery) return;
                if (++ticks >= 95)
                {
                    gallery.Close();
                    return;
                }
                var files = Find<C.ListBox>(gallery, "GalleryFiles");
                var preview = Find<C.Image>(gallery, "GalleryPreview");
                var button = Find<C.Button>(gallery, "GalleryOpen");
                if (files is not { IsVisible: true, HasItems: true } || preview is null || button is null) return;
                if (files.SelectedIndex < 0) files.SelectedIndex = 0;
                if (preview is not { IsVisible: true, Source: W.Media.Imaging.BitmapSource { PixelWidth: > 0, PixelHeight: > 0 } } ||
                    !button.IsEnabled || files.SelectedItem is not C.ListBoxItem item ||
                    !HasTileImage(item)) return;
                opened = true;
                button.RaiseEvent(new W.RoutedEventArgs(C.Button.ClickEvent));
            };
            timer.Start();
            shell.OpenGallery(folder);
            if (!opened || shell.FindName("StatusText") is not C.TextBlock status ||
                !status.Text.Contains("from the gallery", StringComparison.Ordinal))
                throw new InvalidDataException("WPF Gallery did not display and open a saved fixture.");
        }
        finally
        {
            timer.Stop();
            Directory.Delete(folder, recursive: true);
        }
    }

    private static bool HasTileImage(W.DependencyObject root)
    {
        if (root is C.Image { Source: W.Media.Imaging.BitmapSource { PixelWidth: > 0 and <= 144 } }) return true;
        return W.LogicalTreeHelper.GetChildren(root).OfType<W.DependencyObject>().Any(HasTileImage);
    }

    private static T? Find<T>(W.DependencyObject root, string name) where T : W.FrameworkElement
    {
        if (root is T element && element.Name == name) return element;
        foreach (object child in W.LogicalTreeHelper.GetChildren(root))
            if (child is W.DependencyObject logical && Find<T>(logical, name) is { } found)
                return found;
        return null;
    }

}
