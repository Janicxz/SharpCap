using System.Drawing.Imaging;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media.Imaging;
using Forms = System.Windows.Forms;
using W = System.Windows;
using C = System.Windows.Controls;

namespace SharpCap;

internal partial class WpfShell : W.Window
{
    private readonly CaptureForm engine;
    private readonly bool trayEnabled;
    internal W.Window? OwnedDialog { get; private set; }
    internal Forms.IWin32Window NativeOwner => new Win32Owner(new WindowInteropHelper(OwnedDialog ?? this).EnsureHandle());

    internal WpfShell(CaptureForm engine, bool trayEnabled = true)
    {
        this.engine = engine;
        this.trayEnabled = trayEnabled;
        InitializeComponent();
        MenuSave.IsEnabled = false;
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.F1) { engine.WpfHelp(); e.Handled = true; }
            else if (Keyboard.Modifiers == ModifierKeys.Control)
            {
                Action? command = e.Key switch
                {
                    Key.O => engine.WpfOpen, Key.V => engine.WpfPaste, Key.C => engine.WpfCopy,
                    Key.S => engine.WpfSave, Key.G => engine.WpfGallery, _ => null
                };
                if (command is null) return;
                command();
                e.Handled = true;
            }
        };
        DragOver += (_, e) =>
        {
            e.Effects = !engine.WpfBusy && e.Data.GetDataPresent(W.DataFormats.FileDrop) &&
                (e.AllowedEffects & W.DragDropEffects.Copy) != 0 ? W.DragDropEffects.Copy : W.DragDropEffects.None;
            e.Handled = true;
        };
        Drop += (_, e) =>
        {
            if (!engine.WpfBusy && e.Data.GetData(W.DataFormats.FileDrop) is string[] { Length: 1 } paths)
                engine.TryImportImage(paths[0]);
            else Report("Drop one local PNG or JPEG at a time.");
            e.Handled = true;
        };
        StateChanged += (_, _) => { if (trayEnabled && WindowState == W.WindowState.Minimized) Hide(); };
    }

    internal void Report(string? message) => StatusText.Text = message ?? string.Empty;

    internal void SetImage(System.Drawing.Bitmap bitmap)
    {
        PreviewImage.Source = GetImage(bitmap);
        EmptyPreview.Visibility = Visibility.Collapsed;
        CopyButton.IsEnabled = SaveButton.IsEnabled = UploadButton.IsEnabled = MenuSave.IsEnabled = true;
        WorkspaceTabs.SelectedItem = PreviewTab;
    }

    internal static BitmapImage GetImage(System.Drawing.Bitmap bitmap)
    {
        using var buffer = new MemoryStream();
        bitmap.Save(buffer, ImageFormat.Png);
        buffer.Position = 0;
        var source = new BitmapImage();
        source.BeginInit();
        source.CacheOption = BitmapCacheOption.OnLoad;
        source.StreamSource = buffer;
        source.EndInit();
        source.Freeze();
        return source;
    }

    internal Task DispatchCaptureAsync(Func<Task> run) => Dispatcher.InvokeAsync(run).Task.Unwrap();

    internal void ShowFromTray()
    {
        WindowState = W.WindowState.Normal;
        Show();
        Activate();
    }

    private bool? ShowChild(W.Window dialog)
    {
        dialog.Owner = this;
        OwnedDialog = dialog;
        try { return engine.WpfModal(dialog.ShowDialog); }
        finally { OwnedDialog = null; }
    }

    internal void OpenSettings()
    {
        var dialog = new WpfSettings(engine);
        ShowChild(dialog);
    }

    internal void OpenGallery(string? folder)
    {
        var dialog = new WpfGallery(folder);
        if (ShowChild(dialog) == true && dialog.SelectedPath is { } path)
            engine.WpfOpenGalleryImage(path);
    }

    internal void OpenGuide()
    {
        var (dialog, page) = WpfPages.Create("Quick guide", "Capture, save, and find your screenshots.", 590, 575);
        WpfPages.Heading(page, "1. Take a screenshot");
        WpfPages.Paragraph(page, "Capture region lets you drag an area or click a highlighted window. Press Esc or right-click to cancel. Capture full screen takes your primary display.");
        WpfPages.Heading(page, "2. Copy or save");
        WpfPages.Paragraph(page, "Pick an action on the Preview tab. Saving can copy the saved image and show a Windows notification. Set up automatic saving under Settings.");
        WpfPages.Heading(page, "3. Open the gallery");
        WpfPages.Paragraph(page, "Press Ctrl+G, select a saved screenshot, or choose another local folder. Opening an image never triggers automatic save or upload.");
        WpfPages.Heading(page, "4. Use the capture shortcuts");
        WpfPages.Paragraph(page, "New settings use Print Screen for region and Ctrl+Shift+F9 for the primary screen. If Print Screen is taken, SharpCap tries Ctrl+Shift+F10. Change shortcuts in Settings.");
        WpfPages.Heading(page, "5. Share only when you choose");
        WpfPages.Paragraph(page, "SharpCap works locally. Upload only sends the preview after you select a service endpoint and confirm.");
        ShowChild(dialog);
    }

    private void CaptureRegion(object sender, RoutedEventArgs e) => engine.WpfCapture(true);
    private void CaptureScreen(object sender, RoutedEventArgs e) => engine.WpfCapture(false);
    private void OpenImage(object sender, RoutedEventArgs e) => engine.WpfOpen();
    private void PasteImage(object sender, RoutedEventArgs e) => engine.WpfPaste();
    private void CopyImage(object sender, RoutedEventArgs e) => engine.WpfCopy();
    private void SaveImage(object sender, RoutedEventArgs e) => engine.WpfSave();
    private void Upload(object sender, RoutedEventArgs e) => engine.WpfUpload();
    private void Settings(object sender, RoutedEventArgs e) => engine.WpfSettings();
    private void Gallery(object sender, RoutedEventArgs e) => engine.WpfGallery();
    private void Help(object sender, RoutedEventArgs e) => engine.WpfHelp();
    private void About(object sender, RoutedEventArgs e) => engine.WpfAbout();
    private void OutputFolder(object sender, RoutedEventArgs e) => engine.WpfOutputFolder();
    private void Exit(object sender, RoutedEventArgs e) => Close();
    private void MinimizeToTray(object sender, RoutedEventArgs e)
    {
        if (trayEnabled) Hide();
        else WindowState = W.WindowState.Minimized;
    }

    private sealed record Win32Owner(IntPtr Handle) : Forms.IWin32Window;
}
