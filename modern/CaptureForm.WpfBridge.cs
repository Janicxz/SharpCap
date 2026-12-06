namespace SharpCap;

internal sealed partial class CaptureForm
{
    private WpfShell? shell;
    internal QuickCaptureOptions WpfOptions => quickOptions;
    internal bool WpfBusy => capturing || modalBusy || IsDisposed;
    internal string? WpfStatus => status.Text;

    internal void AttachShell(WpfShell host, bool activateDesktopFeatures)
    {
        shell = host;
        _ = Handle; // Isolated HWND for existing native hotkeys and same-session IPC dispatch.
        host.Report(status.Text);
        status.TextChanged += (_, _) => host.Report(status.Text);
        if (!activateDesktopFeatures) return;
        if (tray is not null) tray.Visible = true;
        if (!hotkeyOptions.Enabled) return;
        if (ApplyHotkeyRegistrations(hotkeyOptions) is { } problem)
            status.Text = $"Hotkeys not active: {problem}";
        else if (hotkeys?.RegistrationNotice is { } notice)
            status.Text = notice;
    }

    private async void RequestCapture(bool selectRegion)
    {
        if (shell is null) await CaptureAsync(selectRegion);
        else await shell.DispatchCaptureAsync(() => CaptureAsync(selectRegion));
    }

    internal void WpfCapture(bool region) => RequestCapture(region);
    internal void WpfOpen() => ChooseImage();
    internal void WpfPaste() => PasteImage();
    internal void WpfCopy() => CopyImage();
    internal void WpfSave() => SaveImage();
    internal void WpfUpload() => OpenUpload();
    internal void WpfAbout() => ShowAbout();
    internal void WpfOutputFolder() => OpenOutputFolder();
    internal void WpfSettings() => OpenSettings();
    internal void WpfGallery() => OpenGallery();
    internal void WpfHelp() => OpenHelp();

    internal bool? WpfModal(Func<bool?> show)
    {
        bool alreadyBusy = modalBusy;
        modalBusy = true;
        try { return show(); }
        finally { modalBusy = alreadyBusy; }
    }

    internal void WpfOpenGalleryImage(string path)
    {
        try
        {
            SetPreview(ScreenshotGallery.Open(path));
            status.Text = $"Opened {Path.GetFileName(path)} from the gallery.";
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException or UnauthorizedAccessException or ArgumentException)
        {
            status.Text = ex is InvalidDataException ? ex.Message : "Could not open this image. It may have moved.";
        }
    }

    internal void WpfSetQuick(bool copy, bool save, bool copySaved)
    {
        if (save && string.IsNullOrWhiteSpace(quickOptions.Folder)) ChooseQuickFolder();
        ChangeQuickOptions(quickOptions with
        {
            CopyImage = copy, CopySavedImage = copySaved, SavePng = save && !string.IsNullOrWhiteSpace(quickOptions.Folder)
        });
    }

    internal void WpfChooseFolder() => ChooseQuickFolder();
    internal void WpfSetOutput(ImageExportOptions value) => ChangeQuickOptions(quickOptions with { Export = value });
    internal CaptureHotkeyOptions WpfHotkeyOptions => hotkeyOptions;
    internal string? WpfSetHotkeys(CaptureHotkeyOptions value) => SaveHotkeyOptions(value);
    internal void WpfHighlight() => ChooseRegionAccent();
    internal FeedbackOptions WpfFeedbackOptions => feedbackOptions;
    internal void WpfSetFeedback(FeedbackOptions value) => SaveFeedbackOptions(value);
    internal string[] WpfDiagnostics => captureFeedback.Diagnostics();
    internal void WpfExplorer() => ConfigureExplorerMenu();
    internal void WpfStartup() => ConfigureWindowsStartup();
    internal async Task WpfUpdate()
    {
        using var state = new Button();
        await CheckForUpdatesAsync(state);
    }
}
