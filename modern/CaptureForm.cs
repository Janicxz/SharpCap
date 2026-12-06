using System.Diagnostics;
using System.Media;
using System.Runtime.InteropServices;

namespace SharpCap;

internal sealed partial class CaptureForm : Form
{
    private readonly PictureBox preview = new() { Name = "CapturePreview", Dock = DockStyle.Fill, SizeMode = PictureBoxSizeMode.Zoom,
        BackColor = SystemInformation.HighContrast ? SystemColors.Window : Color.FromArgb(28, 33, 43), AccessibleName = "Capture preview" };
    private readonly ToolStripStatusLabel status = new("Ready. Captures stay on this PC.");
    private readonly Button screen = new() { Name = "CaptureScreenButton", Text = "Capture full screen", AutoSize = true };
    private readonly Button region = new() { Name = "CaptureRegionButton", Text = "Capture region", AutoSize = true };
    private readonly Button open = new() { Name = "OpenImageButton", Text = "Open image…", AutoSize = true };
    private readonly Button paste = new() { Name = "PasteImageButton", Text = "Paste clipboard image", AutoSize = true };
    private readonly Button upload = new() { Text = "Upload…", AutoSize = true, Enabled = false };
    private readonly Button copy = new() { Text = "Copy image", AutoSize = true, Enabled = false };
    private readonly Button save = new() { Text = "Save As…", AutoSize = true, Enabled = false };
    private readonly ExplorerHandoff explorerHandoff = new(new RegistryExplorerVerbStore());
    private readonly CaptureWorkflow captureWorkflow = new(CaptureImage.PrimaryScreen);
    private readonly CaptureFeedback captureFeedback = new();
    private readonly string? feedbackPath;
    private FeedbackOptions feedbackOptions;
    private readonly ToolStripMenuItem? trayCopy;
    private readonly ContextMenuStrip? trayMenu;
    private readonly NotifyIcon? tray;
    private readonly CheckBox quickCopy = new() { Text = "Copy image after capture", AutoSize = true, Margin = new Padding(3, 7, 9, 3) };
    private readonly CheckBox copySaved = new() { Text = "Copy saved image to clipboard", AutoSize = true };
    private readonly CheckBox quickSave = new() { Text = "Save PNG after capture", AutoSize = true, Margin = new Padding(3, 7, 9, 3) };
    private readonly Button quickFolder = new() { Text = "Choose folder…", AutoSize = true, AccessibleName = "Choose quick save folder" };
    private readonly Button openOutput = new() { Text = "Open output folder", AutoSize = true, Enabled = false };
    private readonly Button settings = new() { Name = "SettingsButton", Text = "Settings…", AutoSize = true };
    private readonly Button exportOptions = new() { Text = "Save options…", AutoSize = true };
    private readonly ToolTip quickHelp = new();
    private readonly string? settingsPath;
    private QuickCaptureOptions quickOptions;
    private bool updatingQuickOptions;
    private readonly string? regionAccentPath;
    private Color regionAccent = RegionAccent.Default;
    private bool capturing;
    private bool modalBusy;
    private readonly string? hotkeySettingsPath;
    private CaptureHotkeyOptions hotkeyOptions;
    private CaptureHotkeys? hotkeys;
    private readonly SettingsWindow settingsWindow;
    private readonly Font headingFont = new(SystemFonts.MessageBoxFont ?? SystemFonts.DefaultFont, FontStyle.Bold);
    private readonly TabControl views = new() { Name = "MainViews", Dock = DockStyle.Fill };
    private readonly TabPage capturePage = new("Capture") { UseVisualStyleBackColor = true };
    private readonly TabPage previewPage = new("Preview") { UseVisualStyleBackColor = true };
    private IWin32Window DialogOwner => shell?.NativeOwner ?? (settingsWindow is { Visible: true } ? settingsWindow : this);

    public CaptureForm(bool enableTray = true, string? captureSettingsPath = null, bool loadSettings = true)
    {
        settingsPath = loadSettings ? captureSettingsPath ?? QuickCaptureSettings.DefaultPath : null;
        quickOptions = settingsPath is null ? new() : QuickCaptureSettings.Load(settingsPath);
        hotkeySettingsPath = loadSettings ? CaptureHotkeySettings.DefaultPath : null;
        hotkeyOptions = hotkeySettingsPath is null ? CaptureHotkeyOptions.Defaults with { Enabled = false } : CaptureHotkeySettings.Load(hotkeySettingsPath);
        regionAccentPath = settingsPath is null ? null : RegionAccent.PathFor(settingsPath);
        if (regionAccentPath is not null) regionAccent = RegionAccent.Load(regionAccentPath);
        feedbackPath = loadSettings ? FeedbackOptions.DefaultPath : null;
        feedbackOptions = feedbackPath is null ? new() : FeedbackOptions.Load(feedbackPath);
        Text = "SharpCap";
        AutoScaleDimensions = new SizeF(96, 96);
        AutoScaleMode = AutoScaleMode.Dpi;
        ClientSize = new Size(420, 345);
        MinimumSize = Size;
        StartPosition = FormStartPosition.CenterScreen;

        var configureHotkeys = new Button { Text = "Hotkeys…", AutoSize = true, AccessibleName = "Configure global capture hotkeys" };
        configureHotkeys.Click += (_, _) => ConfigureHotkeys();
        Shown += (_, _) =>
        {
            if (!loadSettings || !hotkeyOptions.Enabled) return;
            if (ApplyHotkeyRegistrations(hotkeyOptions) is { } problem)
                status.Text = $"Hotkeys not active: {problem}";
            else if (hotkeys?.RegistrationNotice is { } notice)
                status.Text = notice;
        };
        var highlight = new Button { Text = "Highlight color…", AutoSize = true };
        highlight.Click += (_, _) => ChooseRegionAccent();
        var feedback = new Button { Text = "Feedback…", AutoSize = true };
        feedback.Click += (_, _) => OpenFeedback();
        RefreshQuickOptions();
        quickHelp.SetToolTip(quickCopy, "Copies each new screenshot to the Windows clipboard, replacing its previous contents.");
        quickCopy.CheckedChanged += (_, _) =>
        {
            if (!updatingQuickOptions) ChangeQuickOptions(quickOptions with { CopyImage = quickCopy.Checked });
        };
        copySaved.CheckedChanged += (_, _) =>
        {
            if (!updatingQuickOptions) ChangeQuickOptions(quickOptions with { CopySavedImage = copySaved.Checked });
        };
        quickSave.CheckedChanged += (_, _) =>
        {
            if (updatingQuickOptions) return;
            if (quickSave.Checked && string.IsNullOrWhiteSpace(quickOptions.Folder))
            {
                ChooseQuickFolder();
                RefreshQuickOptions();
            }
            else
                ChangeQuickOptions(quickOptions with { SavePng = quickSave.Checked });
        };
        quickFolder.Click += (_, _) => ChooseQuickFolder();
        openOutput.Click += (_, _) => OpenOutputFolder();
        exportOptions.Click += (_, _) =>
        {
            using var dialog = new ExportOptionsDialog(quickOptions.Output);
            if (ShowCaptureDialog(() => dialog.ShowDialog(DialogOwner)) == DialogResult.OK)
                ChangeQuickOptions(quickOptions with { Export = dialog.SelectedOptions });
        };
        var updates = new Button { Text = "Check for updates…", AutoSize = true };
        updates.Click += async (_, _) => await CheckForUpdatesAsync(updates);
        var startup = new Button { Text = "Windows startup…", AutoSize = true };
        startup.Click += (_, _) => ConfigureWindowsStartup();
        var explorer = new Button { Text = "Explorer menu…", AutoSize = true, Enabled = enableTray };
        explorer.Click += (_, _) => ConfigureExplorerMenu();
        settingsWindow = new SettingsWindow(
            [quickCopy, quickSave, quickFolder, exportOptions, configureHotkeys, highlight, copySaved],
            [feedback, explorer, startup, updates]);
        status.TextChanged += (_, _) =>
        {
            if (settingsWindow.Visible) settingsWindow.Report(status.Text ?? string.Empty);
        };
        settings.Click += (_, _) => OpenSettings();

        var minimize = new Button { Text = "Minimize to tray", AutoSize = true, Visible = enableTray };
        minimize.Click += (_, _) => WindowState = FormWindowState.Minimized;
        var commands = BuildCapturePage(minimize, enableTray);

        var previewActions = new TableLayoutPanel { Dock = DockStyle.Top, Height = 45,
            ColumnCount = 3, RowCount = 1, Padding = new Padding(8, 4, 8, 4), Margin = Padding.Empty };
        previewActions.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        Button[] previewButtons = [copy, save, upload];
        for (int i = 0; i < previewButtons.Length; i++)
        {
            previewActions.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f / previewButtons.Length));
            previewButtons[i].AutoSize = false;
            previewButtons[i].Dock = DockStyle.Fill;
            previewActions.Controls.Add(previewButtons[i], i, 0);
        }
        previewPage.Controls.Add(preview);
        previewPage.Controls.Add(previewActions);
        views.TabPages.AddRange([capturePage, previewPage]);

        preview.Paint += (_, e) =>
        {
            if (preview.Image is null)
                TextRenderer.DrawText(e.Graphics, "No image yet. Capture, paste, or open one.",
                    Font, preview.ClientRectangle, SystemInformation.HighContrast ? SystemColors.WindowText : Color.White,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak);
        };

        var bar = new StatusStrip();
        status.Spring = true;
        status.TextAlign = ContentAlignment.MiddleLeft;
        bar.Items.Add(status);
        Controls.Add(views);
        Controls.Add(bar);
        MainMenuStrip = BuildMenu();
        Controls.Add(MainMenuStrip);

        screen.Click += async (_, _) => await CaptureAsync(selectRegion: false);
        region.Click += async (_, _) => await CaptureAsync(selectRegion: true);
        open.Click += (_, _) => ChooseImage();
        foreach (Control dropTarget in new Control[] { capturePage, commands, previewPage, preview })
        {
            dropTarget.AllowDrop = true;
            dropTarget.DragEnter += (_, e) => e.Effect =
                !capturing && !modalBusy && (e.AllowedEffect & DragDropEffects.Copy) != 0 &&
                e.Data?.GetDataPresent(DataFormats.FileDrop, autoConvert: false) == true
                    ? DragDropEffects.Copy : DragDropEffects.None;
            dropTarget.DragDrop += (_, e) => TryImportDroppedImage(e.Data);
        }

        paste.Click += (_, _) => PasteImage();
        upload.Click += (_, _) => OpenUpload();
        copy.Click += (_, _) => CopyImage();
        save.Click += (_, _) => SaveImage();

        if (enableTray)
        {
            trayMenu = new ContextMenuStrip();
            trayMenu.Items.Add("Open SharpCap", null, (_, _) => ShowWindow());
            trayMenu.Items.Add("Capture screen", null, (_, _) => RequestCapture(selectRegion: false));
            trayMenu.Items.Add("Capture region", null, (_, _) => RequestCapture(selectRegion: true));
            trayCopy = new ToolStripMenuItem("Copy last image", null, (_, _) =>
            {
                if (!capturing) CopyImage(fromTray: true);
            }) { Enabled = false };
            trayMenu.Items.Add(trayCopy);
            trayMenu.Items.Add(new ToolStripSeparator());
            trayMenu.Items.Add("Settings…", null, (_, _) =>
            {
                if (capturing || modalBusy) return;
                ShowWindow();
                OpenSettings();
            });
            trayMenu.Items.Add("Exit", null, (_, _) => { if (shell is not null) shell.Close(); else Close(); });
            tray = new NotifyIcon { Text = "SharpCap", Icon = SystemIcons.Application, ContextMenuStrip = trayMenu };
            tray.DoubleClick += (_, _) => ShowWindow();
            Shown += (_, _) => tray.Visible = true;
            Resize += (_, _) => { if (WindowState == FormWindowState.Minimized) Hide(); };
        }
    }

    private TableLayoutPanel BuildCapturePage(Button minimize, bool enableTray)
    {
        var grid = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 7, Padding = new Padding(16, 13, 16, 12),
            Margin = Padding.Empty, GrowStyle = TableLayoutPanelGrowStyle.FixedSize,
            BackColor = SystemInformation.HighContrast ? SystemColors.Window : Color.FromArgb(248, 250, 253),
            ForeColor = SystemColors.WindowText,
        };
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        foreach (int height in new[] { 24, 34, 51, 15, 41 })
            grid.RowStyles.Add(new RowStyle(SizeType.Absolute, height));
        grid.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        grid.RowStyles.Add(new RowStyle(SizeType.Absolute, 41));

        var title = new Label { Text = "Take a screenshot", Font = headingFont, Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft, Margin = new Padding(3, 0, 3, 0) };
        var description = new Label { Text = "Select an area or grab the primary screen.", Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.TopLeft, Margin = new Padding(3, 1, 3, 0) };
        grid.Controls.Add(title, 0, 0);
        grid.SetColumnSpan(title, 2);
        grid.Controls.Add(description, 0, 1);
        grid.SetColumnSpan(description, 2);

        AddCommand(region, 0, 2, primary: true);
        AddCommand(screen, 1, 2);
        paste.Text = "Paste image";
        AddCommand(paste, 0, 4);
        AddCommand(open, 1, 4);
        AddCommand(settings, 0, 6);
        if (enableTray) AddCommand(minimize, 1, 6);
        capturePage.Controls.Add(grid);
        return grid;

        void AddCommand(Button button, int column, int row, bool primary = false)
        {
            button.AutoSize = false;
            button.Dock = DockStyle.Fill;
            button.Margin = new Padding(3);
            if (primary && !SystemInformation.HighContrast)
            {
                button.FlatStyle = FlatStyle.Flat;
                button.FlatAppearance.BorderColor = Color.FromArgb(29, 68, 151);
                button.FlatAppearance.MouseOverBackColor = Color.FromArgb(31, 74, 166);
                button.FlatAppearance.MouseDownBackColor = Color.FromArgb(23, 55, 127);
                button.UseVisualStyleBackColor = false;
                button.BackColor = Color.FromArgb(37, 88, 192);
                button.ForeColor = Color.White;
                button.Font = headingFont;
            }

            grid.Controls.Add(button, column, row);
        }
    }

    private MenuStrip BuildMenu()
    {
        var menu = new MenuStrip { Name = "SharpCapMenu", AccessibleName = "SharpCap menu", Dock = DockStyle.Top };
        var file = new ToolStripMenuItem("&File");
        file.DropDownItems.Add(Command("&Open image…", ChooseImage, Keys.Control | Keys.O));
        var saveCommand = Command("&Save As…", SaveImage, Keys.Control | Keys.S);
        var folderCommand = Command("Open output &folder", OpenOutputFolder);
        file.DropDownItems.AddRange([saveCommand, folderCommand, new ToolStripSeparator(),
            Command("Se&ttings…", OpenSettings), new ToolStripSeparator(), Command("E&xit", Close)]);
        saveCommand.Enabled = save.Enabled;
        folderCommand.Enabled = openOutput.Enabled;
        save.EnabledChanged += (_, _) => saveCommand.Enabled = save.Enabled;
        openOutput.EnabledChanged += (_, _) => folderCommand.Enabled = openOutput.Enabled;

        var capture = new ToolStripMenuItem("&Capture");
        var regionCommand = new ToolStripMenuItem("Capture &region");
        regionCommand.Click += async (_, _) => await CaptureAsync(selectRegion: true);
        var screenCommand = new ToolStripMenuItem("Capture &full screen");
        screenCommand.Click += async (_, _) => await CaptureAsync(selectRegion: false);
        var copyCommand = Command("&Copy preview", () => CopyImage(), Keys.Control | Keys.C);
        capture.DropDownItems.AddRange([regionCommand, screenCommand, new ToolStripSeparator(),
            Command("&Paste image", PasteImage, Keys.Control | Keys.V), copyCommand]);
        copyCommand.Enabled = copy.Enabled;
        copy.EnabledChanged += (_, _) => copyCommand.Enabled = copy.Enabled;

        var help = new ToolStripMenuItem("&Help");
        var guide = Command("&Quick guide", OpenHelp, Keys.F1);
        guide.Name = "QuickGuideCommand";
        help.DropDownItems.Add(guide);
        help.DropDownItems.Add(Command("&About SharpCap", ShowAbout));
        var gallery = Command("&Gallery", OpenGallery, Keys.Control | Keys.G);
        gallery.Name = "GalleryCommand";
        gallery.ToolTipText = "Browse screenshots saved on disk (Ctrl+G)";
        menu.Items.AddRange([file, capture, gallery, help]);
        return menu;

        static ToolStripMenuItem Command(string text, Action run, Keys shortcut = Keys.None)
        {
            var item = new ToolStripMenuItem(text) { ShortcutKeys = shortcut };
            item.Click += (_, _) => run();
            return item;
        }
    }

    private void OpenGallery()
    {
        if (capturing || modalBusy || IsDisposed) return;
        if (shell is not null) { shell.OpenGallery(quickOptions.LastSavedFolder ?? quickOptions.Folder); return; }
        using var gallery = new GalleryWindow(quickOptions.LastSavedFolder ?? quickOptions.Folder);
        if (ShowCaptureDialog(() => gallery.ShowDialog(this)) != DialogResult.OK ||
            gallery.SelectedPath is not { } path)
            return;
        try
        {
            SetPreview(ScreenshotGallery.Open(path));
            status.Text = $"Opened {Path.GetFileName(path)} from the gallery.";
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException or UnauthorizedAccessException or ArgumentException or System.Security.SecurityException)
        {
            status.Text = ex is InvalidDataException ? ex.Message : "Could not open this image. It may have moved.";
        }
    }

    private void RememberSavedFolder(string file)
    {
        try
        {
            if (Path.GetDirectoryName(file) is not { } folder) return;
            folder = ScreenshotGallery.EnsureLocal(folder);
            if (string.Equals(folder, quickOptions.LastSavedFolder, StringComparison.OrdinalIgnoreCase)) return;
            quickOptions = quickOptions with { LastSavedFolder = folder };
            if (settingsPath is not null) QuickCaptureSettings.Save(settingsPath, quickOptions);
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException or UnauthorizedAccessException or ArgumentException or System.Security.SecurityException)
        {
            // Saving the screenshot succeeded; remembering an eligible gallery folder is optional.
        }
    }

    private void OpenHelp()
    {
        if (capturing || modalBusy || IsDisposed) return;
        if (shell is not null) { shell.OpenGuide(); return; }
        using var help = new HelpWindow();
        ShowCaptureDialog(() => help.ShowDialog(this));
    }

    private void ShowAbout()
    {
        if (capturing || modalBusy || IsDisposed) return;
        int? build = ReleaseUpdates.ReadCurrentBuild(Path.Combine(AppContext.BaseDirectory, "BUILD-NUMBER.txt"));
        string version = build is > 0 ? $"Build {build}" : "Development build";
        ShowCaptureDialog(() => MessageBox.Show(DialogOwner, $"SharpCap\n{version}\n\nA local-first Windows screenshot tool.",
            "About SharpCap", MessageBoxButtons.OK, MessageBoxIcon.Information));
    }

    private void OpenSettings()
    {
        if (capturing || modalBusy || IsDisposed) return;
        if (shell is not null) { shell.OpenSettings(); return; }
        settingsWindow.Report("Changes apply as you make them.");
        ShowCaptureDialog(() => settingsWindow.ShowDialog(this));
    }

    private void ConfigureWindowsStartup()
    {
        try
        {
            var setting = new WindowsStartup(new StartupRegistryStore());
            bool enabled = setting.Current is not null;
            string prompt = enabled
                ? "SharpCap is set to open when you sign in. Turn that off for this Windows account?"
                : "Open SharpCap when you sign in to this Windows account? It won't capture anything automatically.";
            if (ShowCaptureDialog(() => MessageBox.Show(DialogOwner, prompt, "Windows startup",
                MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2)) != DialogResult.Yes)
                return;
            if (enabled)
            {
                setting.Disable();
                status.Text = "SharpCap no longer opens at sign-in.";
            }
            else
            {
                setting.Enable(Environment.ProcessPath ?? "");
                status.Text = "SharpCap will open at the next sign-in.";
            }
        }
        catch (InvalidOperationException ex)
        {
            status.Text = ex.Message;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            status.Text = "Windows startup settings could not be changed.";
        }
    }

    private async Task CheckForUpdatesAsync(Button link)
    {
        if (!link.Enabled) return;
        link.Enabled = false;
        status.Text = "Checking GitHub Releases…";
        try
        {
            var current = ReleaseUpdates.ReadCurrentBuild(Path.Combine(AppContext.BaseDirectory, "BUILD-NUMBER.txt"));
            var release = await ReleaseUpdates.CheckAsync(current, CancellationToken.None);
            if (IsDisposed) return;
            status.Text = release.Status switch
            {
                UpdateStatus.Available => $"SharpCap build {release.Latest} is available.",
                UpdateStatus.LocalBuild => $"Latest published build: {release.Latest}. This copy has no build number.",
                UpdateStatus.Current when current > release.Latest => "This build is newer than the latest published build.",
                UpdateStatus.Current => "SharpCap is up to date.",
                _ => "Could not check for a SharpCap update. Try again later.",
            };
            if (release.Page is not null && (settingsWindow.Visible || shell?.OwnedDialog is { IsVisible: true }) &&
                ShowCaptureDialog(() => MessageBox.Show(DialogOwner, status.Text + "\n\nOpen the release page for the ZIP and SHA-256 checksum? Nothing will be installed.",
                    "SharpCap updates", MessageBoxButtons.YesNo, MessageBoxIcon.Information, MessageBoxDefaultButton.Button2))
                    == DialogResult.Yes)
                Process.Start(new ProcessStartInfo(release.Page.AbsoluteUri) { UseShellExecute = true })?.Dispose();
        }
        catch (System.ComponentModel.Win32Exception)
        {
            if (!IsDisposed) status.Text = "Could not open the release page.";
        }
        finally
        {
            if (!IsDisposed) link.Enabled = true;
        }
    }

    private void ShowWindow()
    {
        if (capturing) return;
        if (shell is not null) { shell.ShowFromTray(); return; }
        WindowState = FormWindowState.Normal;
        Show();
        Activate();
    }

    private async Task CaptureAsync(bool selectRegion)
    {
        if (capturing || modalBusy || IsDisposed) return;
        bool startedInTray = tray is not null && !(shell?.IsVisible ?? Visible);
        bool stayHidden = false;
        capturing = true;
        if (shell is not null) shell.Hide(); else Hide();
        try
        {
            // Let the main window (or the tray menu) leave the compositor before copying pixels.
            await Task.Delay(180);
            if (IsDisposed) return;

            Bitmap? screenshot = selectRegion
                ? DesktopRegion.Select(regionAccent)
                : captureWorkflow.AcquireScreen(Screen.PrimaryScreen?.Bounds
                    ?? throw new InvalidOperationException("No primary display is available."));

            if (screenshot is null)
            {
                status.Text = "Region capture cancelled.";
                ReportFeedback(CaptureOutcome.Cancelled);
                stayHidden = true;
            }
            else
                stayHidden = FinishCapture(screenshot);
        }
        catch (Exception ex)
        {
            if (!IsDisposed)
            {
                status.Text = $"Capture failed: {ex.Message}";
                ReportFeedback(CaptureOutcome.CaptureFailed);
            }
        }
        finally
        {
            capturing = false;
            if (!IsDisposed && !(startedInTray && stayHidden)) ShowWindow();
        }
    }

    private void ChooseRegionAccent()
    {
        using var picker = new ColorDialog { Color = regionAccent, FullOpen = true };
        if (ShowCaptureDialog(() => picker.ShowDialog(DialogOwner)) != DialogResult.OK) return;
        regionAccent = picker.Color;
        if (regionAccentPath is null) return;
        try { RegionAccent.Save(regionAccentPath, regionAccent); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            status.Text = "The highlight will not be remembered for next time.";
        }
    }

    private bool FinishCapture(Bitmap bitmap)
    {
        SetPreview(bitmap);
        var actions = QuickCapture.Run(bitmap, quickOptions, Clipboard.SetImage);
        if (actions.SavedPath is { } savedPath) RememberSavedFolder(savedPath);
        if (actions.StatusText() is { } message)
            status.Text = message;
        ReportFeedback(CaptureFeedback.FromQuickActions(actions));
        return actions.AllSucceeded;
    }

    private void ConfigureHotkeys()
    {
        using var dialog = new HotkeyOptionsDialog(hotkeyOptions, SaveHotkeyOptions);
        ShowCaptureDialog(() => dialog.ShowDialog(DialogOwner));
    }

    private string? SaveHotkeyOptions(CaptureHotkeyOptions options)
    {
        if (ApplyHotkeyRegistrations(options) is { } problem) return problem;
        hotkeyOptions = options;
        try
        {
            if (hotkeySettingsPath is not null) CaptureHotkeySettings.Save(hotkeySettingsPath, options);
            status.Text = options.Enabled ? hotkeys?.RegistrationNotice ?? $"Hotkeys active: {options.Screen} / {options.Region}."
                : "Global capture hotkeys disabled.";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            status.Text = "Hotkey changes are active, but could not be saved for next time.";
        }
        return null;
    }

    private string? ApplyHotkeyRegistrations(CaptureHotkeyOptions options)
    {
        try
        {
            if (options.Enabled)
                hotkeys ??= new CaptureHotkeys(selectRegion => RequestCapture(selectRegion));
            return hotkeys?.Apply(options);
        }
        catch (System.ComponentModel.Win32Exception ex)
        {
            return $"Windows could not start global capture hotkeys (error {ex.NativeErrorCode}).";
        }
    }

    private DialogResult ShowCaptureDialog(Func<DialogResult> show)
    {
        bool alreadyBusy = modalBusy;
        modalBusy = true;
        try { return show(); }
        finally { modalBusy = alreadyBusy; }
    }

    private void ReportFeedback(CaptureOutcome outcome)
    {
        Action<FeedbackNotice>? banner = tray is { Visible: true } icon
            ? notice => icon.ShowBalloonTip(3000, "SharpCap", notice.Text,
                notice.Warning ? ToolTipIcon.Warning : ToolTipIcon.Info)
            : null;
        captureFeedback.Record(outcome, feedbackOptions, banner,
            warning => (warning ? SystemSounds.Exclamation : SystemSounds.Asterisk).Play());
    }

    private void OpenFeedback()
    {
        using var dialog = new FeedbackDialog(feedbackOptions, captureFeedback.Diagnostics());
        if (ShowCaptureDialog(() => dialog.ShowDialog(DialogOwner)) != DialogResult.OK) return;
        SaveFeedbackOptions(dialog.Selection);
    }

    private void SaveFeedbackOptions(FeedbackOptions value)
    {
        feedbackOptions = value;
        if (feedbackPath is null) return;
        try
        {
            feedbackOptions.Save(feedbackPath);
            status.Text = "Capture feedback settings saved.";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            status.Text = "These feedback settings could not be saved for next time.";
        }
    }

    private void ChooseQuickFolder()
    {
        using var picker = new FolderBrowserDialog
        {
            Description = "Choose where SharpCap saves new captures",
            UseDescriptionForTitle = true,
            ShowNewFolderButton = true,
        };
        if (Directory.Exists(quickOptions.Folder))
            picker.SelectedPath = quickOptions.Folder!;
        if (ShowCaptureDialog(() => picker.ShowDialog(DialogOwner)) == DialogResult.OK)
            ChangeQuickOptions(quickOptions with { SavePng = true, Folder = picker.SelectedPath });
    }

    private void OpenOutputFolder()
    {
        if (!Directory.Exists(quickOptions.Folder))
        {
            status.Text = "Output folder unavailable. Choose a folder first.";
            return;
        }

        try
        {
            using var process = Process.Start(new ProcessStartInfo(Path.GetFullPath(quickOptions.Folder!)) { UseShellExecute = true });
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException or ArgumentException or IOException)
        {
            status.Text = "Could not open the output folder.";
        }
    }

    private void ChangeQuickOptions(QuickCaptureOptions options)
    {
        quickOptions = options;
        RefreshQuickOptions();
        if (settingsPath is null) return;
        try
        {
            QuickCaptureSettings.Save(settingsPath, options);
            status.Text = "Quick capture settings saved.";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            status.Text = "These capture settings could not be saved for next time.";
        }
    }

    private void RefreshQuickOptions()
    {
        updatingQuickOptions = true;
        quickCopy.Checked = quickOptions.CopyImage;
        quickSave.Checked = quickOptions.SavePng;
        copySaved.Checked = quickOptions.CopySavedImage;
        quickSave.Text = $"Save {(quickOptions.Output.Format == ExportFormat.Jpeg ? "JPEG" : quickOptions.Output.Extension.ToUpperInvariant())} after capture";
        openOutput.Enabled = !string.IsNullOrWhiteSpace(quickOptions.Folder);
        quickFolder.Text = quickOptions.Folder is null ? "Choose folder…" : "Change folder…";
        quickHelp.SetToolTip(quickFolder, quickOptions.Folder ?? "Choose a folder for automatic image saves.");
        updatingQuickOptions = false;
    }

    internal void SetPreview(Bitmap bitmap)
    {
        var previous = preview.Image;
        preview.Image = bitmap;
        views.SelectedTab = previewPage;
        previous?.Dispose();
        upload.Enabled = copy.Enabled = save.Enabled = true;
        if (trayCopy is not null) trayCopy.Enabled = true;
        status.Text = $"Ready: {bitmap.Width} × {bitmap.Height} pixels.";
        shell?.SetImage(bitmap);
    }

    private void ChooseImage()
    {
        using var picker = new OpenFileDialog
        {
            Title = "Open an image in SharpCap",
            Filter = ImageImport.FileFilter,
            CheckFileExists = true,
            Multiselect = false,
            RestoreDirectory = true,
        };
        if (ShowCaptureDialog(() => picker.ShowDialog(DialogOwner)) == DialogResult.OK)
            TryImportImage(picker.FileName);
    }

    internal async Task<ImageOpenResponse> OpenForwardedImageAsync(string path, CancellationToken token)
    {
        if (IsDisposed || !IsHandleCreated)
            return ImageOpenResponse.Busy;
        var response = new TaskCompletionSource<ImageOpenResponse>(TaskCreationOptions.RunContinuationsAsynchronously);
        try
        {
            BeginInvoke(() =>
            {
                if (token.IsCancellationRequested || IsDisposed || capturing || modalBusy)
                {
                    response.TrySetResult(ImageOpenResponse.Busy);
                    return;
                }
                try
                {
                    bool opened = TryImportImage(path);
                    ShowWindow();
                    response.TrySetResult(opened ? ImageOpenResponse.Opened : ImageOpenResponse.Rejected);
                }
                catch (Exception)
                {
                    status.Text = "SharpCap could not open the forwarded image.";
                    response.TrySetResult(ImageOpenResponse.Rejected);
                }
            });
            return await response.Task.WaitAsync(token).ConfigureAwait(false);
        }
        catch (InvalidOperationException)
        {
            return ImageOpenResponse.Busy;
        }
    }

    private void ConfigureExplorerMenu()
    {
        try
        {
            bool installed = explorerHandoff.IsRegistered();
            string prompt = installed
                ? "Remove Open in SharpCap from Explorer for your Windows account?"
                : "Add Open in SharpCap to the right-click menu for PNG and JPEG files? This only affects your Windows account and can be undone here.";
            DialogResult answer = ShowCaptureDialog(() => MessageBox.Show(DialogOwner, prompt,
                "Explorer menu", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2));
            if (installed && answer == DialogResult.Yes)
            {
                explorerHandoff.Disable();
                status.Text = "Removed SharpCap's Explorer menu entries.";
            }
            else if (!installed && answer == DialogResult.Yes)
            {
                explorerHandoff.Enable(Environment.ProcessPath ?? "");
                status.Text = "Open in SharpCap is available in Explorer (under Show more options on Windows 11).";
            }
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException or IOException)
        {
            status.Text = "Could not update the Explorer menu for this Windows account. No other application's menu was changed.";
        }
        catch (InvalidOperationException ex)
        {
            status.Text = ex.Message;
        }
    }

    internal bool TryImportDroppedImage(IDataObject? data)
    {
        if (capturing || modalBusy) return false;
        try
        {
            if (data is not null &&
                data.TryGetData<string[]>(DataFormats.FileDrop, autoConvert: false, out var files) &&
                files is [var path] && !string.IsNullOrWhiteSpace(path))
                return TryImportImage(path);
        }
        catch (ExternalException)
        {
            status.Text = "The dropped file is no longer available.";
            return false;
        }
        status.Text = "Drop one local PNG or JPEG at a time.";
        return false;
    }

    internal bool TryImportImage(string path)
    {
        try
        {
            // Imported files only replace the preview; they never run capture actions.
            SetPreview(ImageImport.Open(path));
            return true;
        }
        catch (InvalidDataException ex)
        {
            status.Text = ex.Message;
            return false;
        }
    }

    private void PasteImage()
    {
        try
        {
            using Image? fromClipboard = Clipboard.GetImage();
            if (fromClipboard is null)
                status.Text = "The clipboard does not contain an image.";
            else
                SetPreview(new Bitmap(fromClipboard));
        }
        catch (ExternalException)
        {
            status.Text = "The clipboard is busy or unavailable. Try again.";
        }
    }

    private void CopyImage(bool fromTray = false)
    {
        if (preview.Image is not Image image) return;
        try
        {
            Clipboard.SetImage(image);
            status.Text = "Image copied to the clipboard.";
            if (fromTray) ReportFeedback(CaptureOutcome.PreviewCopied);
        }
        catch (ExternalException)
        {
            status.Text = "The clipboard is busy or unavailable. Try again.";
            if (fromTray)
            {
                ReportFeedback(CaptureOutcome.PreviewCopyFailed);
                ShowWindow();
            }
        }
    }

    private void OpenUpload()
    {
        if (preview.Image is not Image image) return;
        using var dialog = new UploadDialog(image, ReportFeedback);
        ShowCaptureDialog(() => dialog.ShowDialog(DialogOwner));
    }

    private void SaveImage()
    {
        if (preview.Image is not Image image) return;
        ImageExportOptions output = quickOptions.Output;
        using var dialog = new SaveFileDialog { Filter = output.Filter, DefaultExt = output.Extension,
            AddExtension = true, FileName = $"SharpCap-{DateTime.Now:yyyyMMdd-HHmmss}.{output.Extension}" };
        if (ShowCaptureDialog(() => dialog.ShowDialog(DialogOwner)) != DialogResult.OK) return;
        try
        {
            ImageExport.Save(image, dialog.FileName, output, overwrite: true);
            RememberSavedFolder(dialog.FileName);
            string? copyProblem = quickOptions.CopySavedImage ? QuickCapture.CopySavedImage(dialog.FileName, Clipboard.SetImage) : null;
            var saved = new QuickCaptureResult(quickOptions.CopySavedImage && copyProblem is null, dialog.FileName, copyProblem, null);
            status.Text = saved.StatusText() ?? "Image saved.";
            ReportFeedback(CaptureFeedback.FromQuickActions(saved));
        }
        catch (Exception ex)
        {
            status.Text = $"Save failed: {ex.Message}";
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            if (tray is not null) tray.Visible = false;
            hotkeys?.Dispose();
            tray?.Dispose();
            trayMenu?.Dispose();
            settingsWindow.Dispose();
            quickHelp.Dispose();
            var ownImage = preview.Image;
            preview.Image = null;
            ownImage?.Dispose();
        }
        base.Dispose(disposing);
        if (disposing) headingFont.Dispose();
    }
}
