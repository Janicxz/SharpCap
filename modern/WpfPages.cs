using W = System.Windows;
using C = System.Windows.Controls;
using M = System.Windows.Media;

namespace SharpCap;

internal static class WpfPages
{
    internal static M.Brush Ink => W.SystemColors.WindowTextBrush;
    internal static M.Brush Surface => W.SystemColors.WindowBrush;

    internal static (W.Window window, C.StackPanel body) Create(string title, string summary, int width, int height)
    {
        var window = CreateDialog(title, width, height);
        var dock = new C.DockPanel { Margin = new W.Thickness(18, 12, 18, 12) };
        var intro = new C.StackPanel { Margin = new W.Thickness(0, 0, 0, 12) };
        Heading(intro, title, 23);
        Paragraph(intro, summary);
        C.DockPanel.SetDock(intro, C.Dock.Top);
        dock.Children.Add(intro);
        var close = Button("Close");
        close.IsCancel = true;
        close.HorizontalAlignment = W.HorizontalAlignment.Right;
        C.DockPanel.SetDock(close, C.Dock.Bottom);
        dock.Children.Add(close);
        var body = new C.StackPanel();
        dock.Children.Add(new C.ScrollViewer { Content = body, VerticalScrollBarVisibility = C.ScrollBarVisibility.Auto });
        window.Content = dock;
        return (window, body);
    }

    internal static W.Window CreateDialog(string title, int width, int height) => new()
    {
        Title = title, Width = width, Height = height, MinWidth = 410, MinHeight = 330,
        WindowStartupLocation = W.WindowStartupLocation.CenterOwner, ShowInTaskbar = false,
        FontFamily = new M.FontFamily("Segoe UI"), FontSize = 13, Background = Surface, Foreground = Ink,
    };

    internal static C.Button Button(string title, Action? onClick = null)
    {
        var button = new C.Button { Content = title, Padding = new W.Thickness(12, 7, 12, 7),
            HorizontalAlignment = W.HorizontalAlignment.Left, Margin = new W.Thickness(0, 4, 8, 4) };
        if (onClick is not null) button.Click += (_, _) => onClick();
        return button;
    }

    internal static void Heading(C.StackPanel panel, string title, int size = 16) =>
        panel.Children.Add(new C.TextBlock { Text = title, FontSize = size, FontWeight = W.FontWeights.SemiBold,
            TextWrapping = W.TextWrapping.Wrap, Margin = new W.Thickness(0, 7, 0, 4) });

    internal static void Paragraph(C.StackPanel panel, string text) =>
        panel.Children.Add(new C.TextBlock { Text = text, TextWrapping = W.TextWrapping.Wrap,
            Margin = new W.Thickness(0, 0, 3, 10) });
}

internal sealed class WpfSettings : W.Window
{
    internal WpfSettings(CaptureForm engine)
    {
        Title = "SharpCap Settings";
        Width = 660; Height = 640; MinWidth = 460; MinHeight = 420;
        WindowStartupLocation = W.WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;
        SetResourceReference(BackgroundProperty, W.SystemColors.WindowBrushKey);
        SetResourceReference(ForegroundProperty, W.SystemColors.WindowTextBrushKey);
        FontFamily = new M.FontFamily("Segoe UI"); FontSize = 13;
        var dock = new C.DockPanel { Margin = new W.Thickness(19, 13, 19, 13) };
        var header = new C.StackPanel { Margin = new W.Thickness(0, 0, 0, 5) };
        Heading(header, "Settings", 24, W.Automation.AutomationHeadingLevel.Level1);
        WpfPages.Paragraph(header, "Choose what happens after a capture, where files go, and which shortcuts to use.");
        C.DockPanel.SetDock(header, C.Dock.Top);
        dock.Children.Add(header);
        var footer = new C.DockPanel { Margin = new W.Thickness(0, 6, 0, 0) };
        var close = WpfPages.Button("Close");
        close.MinWidth = 88;
        close.Margin = new W.Thickness(12, 4, 0, 4);
        close.IsCancel = true;
        C.DockPanel.SetDock(close, C.Dock.Right);
        footer.Children.Add(close);
        var status = new C.TextBlock { TextWrapping = W.TextWrapping.Wrap,
            MaxHeight = 64, VerticalAlignment = W.VerticalAlignment.Center };
        W.Automation.AutomationProperties.SetLiveSetting(status, W.Automation.AutomationLiveSetting.Polite);
        W.Automation.AutomationProperties.SetAutomationId(status, "SettingsStatus");
        footer.Children.Add(status);
        C.DockPanel.SetDock(footer, C.Dock.Bottom);
        dock.Children.Add(footer);
        var diagnostics = new C.TextBox { IsReadOnly = true, TextWrapping = W.TextWrapping.Wrap, MaxHeight = 95,
            VerticalScrollBarVisibility = C.ScrollBarVisibility.Auto };
        W.Automation.AutomationProperties.SetName(diagnostics, "Recent capture events");
        var tabs = new C.TabControl { Padding = new W.Thickness(0) };
        W.Automation.AutomationProperties.SetName(tabs, "Settings categories");
        dock.Children.Add(tabs);
        Content = dock;

        C.StackPanel Page(string title)
        {
            var body = new C.StackPanel { Margin = new W.Thickness(12, 12, 12, 4) };
            var tab = new C.TabItem { Header = title, Padding = new W.Thickness(14, 7, 14, 7),
                Content = new C.ScrollViewer { Content = body,
                    VerticalScrollBarVisibility = C.ScrollBarVisibility.Auto,
                    HorizontalScrollBarVisibility = C.ScrollBarVisibility.Disabled } };
            W.Automation.AutomationProperties.SetAutomationId(tab, title + "SettingsTab");
            tabs.Items.Add(tab);
            return body;
        }
        C.StackPanel Card(C.StackPanel page, string title, string summary)
        {
            var card = new C.Border { BorderThickness = new W.Thickness(1), CornerRadius = new W.CornerRadius(8),
                Padding = new W.Thickness(16, 8, 16, 13), Margin = new W.Thickness(0, 0, 0, 10) };
            card.SetResourceReference(C.Border.BackgroundProperty, W.SystemColors.ControlBrushKey);
            card.SetResourceReference(C.Border.BorderBrushProperty, W.SystemColors.ActiveBorderBrushKey);
            card.SetResourceReference(System.Windows.Documents.TextElement.ForegroundProperty, W.SystemColors.ControlTextBrushKey);
            var body = new C.StackPanel();
            card.Child = body;
            Heading(body, title, 16, W.Automation.AutomationHeadingLevel.Level2);
            WpfPages.Paragraph(body, summary);
            page.Children.Add(card);
            return body;
        }
        C.CheckBox Check(C.StackPanel body, string title)
        {
            var check = new C.CheckBox { Content = title, Padding = new W.Thickness(4),
                Margin = new W.Thickness(0, 3, 0, 3), VerticalContentAlignment = W.VerticalAlignment.Center };
            body.Children.Add(check);
            return check;
        }

        var capturePage = Page("Capture");
        var capture = Card(capturePage, "After capture", "Choose whether new captures are saved or copied to the clipboard. These settings apply immediately.");
        var save = Check(capture, "Automatically save new captures");
        var copy = Check(capture, "Copy new captures even when not saving");
        var copySaved = Check(capture, "Copy the saved image to the clipboard");
        var folder = new C.TextBlock { TextWrapping = W.TextWrapping.Wrap, Margin = new W.Thickness(0, 7, 0, 1) };
        var location = Card(capturePage, "Save location", "Automatic saves and the gallery use this folder.");
        location.Children.Add(folder);
        location.Children.Add(WpfPages.Button("Choose save folder…", () => { engine.WpfChooseFolder(); Update(); }));
        var selection = Card(capturePage, "Selection outline", "Change the outline color when picking a region or window.");
        selection.Children.Add(WpfPages.Button("Selection outline…", () => { engine.WpfHighlight(); Update(); }));

        var output = Card(Page("Output"), "File format and quality",
            "PNG keeps every pixel. JPEG trades some detail for a smaller file. Use Apply to save output changes.");
        var selectedOutput = engine.WpfOptions.Output;
        var format = new C.ComboBox { ItemsSource = Enum.GetValues<ExportFormat>(), SelectedItem = selectedOutput.Format,
            Width = 180, HorizontalAlignment = W.HorizontalAlignment.Left };
        W.Automation.AutomationProperties.SetName(format, "Output format");
        WpfPages.Heading(output, "Output format", 13);
        output.Children.Add(format);
        var qualityLabel = new C.TextBlock { Margin = new W.Thickness(0, 12, 0, 4) };
        output.Children.Add(qualityLabel);
        var quality = new C.Slider { Minimum = 1, Maximum = 100, Value = selectedOutput.JpegQuality, TickFrequency = 1,
            IsSnapToTickEnabled = true, IsEnabled = selectedOutput.Format == ExportFormat.Jpeg };
        W.Automation.AutomationProperties.SetName(quality, "JPEG quality");
        void UpdateQuality()
        {
            quality.IsEnabled = format.SelectedItem is ExportFormat.Jpeg;
            qualityLabel.Text = quality.IsEnabled ? $"JPEG quality: {(int)quality.Value} / 100"
                : "JPEG quality (available when JPEG is selected)";
        }
        quality.ValueChanged += (_, _) => UpdateQuality();
        format.SelectionChanged += (_, _) => UpdateQuality();
        UpdateQuality();
        output.Children.Add(quality);
        var shadow = Check(output, "Add a shadow to saved images");
        shadow.IsChecked = selectedOutput.DropShadow;
        output.Children.Add(WpfPages.Button("Apply output options", () =>
        {
            if (format.SelectedItem is not ExportFormat selected) return;
            engine.WpfSetOutput(new ImageExportOptions(selected, (int)quality.Value, shadow.IsChecked == true));
            Update();
        }));

        var shortcuts = Card(Page("Hotkeys"), "Global capture shortcuts",
            "Capture while another app has focus. If Windows already uses Print Screen, SharpCap tries Ctrl+Shift+F10. Use Apply to save shortcut changes.");
        var initialKeys = engine.WpfHotkeyOptions;
        var enabled = Check(shortcuts, "Enable global hotkeys");
        enabled.IsChecked = initialKeys.Enabled;
        var screen = CreateChord(shortcuts, "Capture full screen", initialKeys.Screen);
        var region = CreateChord(shortcuts, "Capture region", initialKeys.Region);
        shortcuts.Children.Add(WpfPages.Button("Apply shortcuts", () =>
        {
            var value = enabled.IsChecked == true ? new CaptureHotkeyOptions(true, screen(), region())
                : initialKeys with { Enabled = false };
            if (engine.WpfSetHotkeys(value) is { } problem) Report($"Could not apply shortcuts: {problem}");
            else Update();
        }));

        var windowsPage = Page("Windows");
        var windows = Card(windowsPage, "Notifications and sound",
            "Choose which capture events get a Windows notification or sound. These settings apply immediately.");
        var feedback = engine.WpfFeedbackOptions;
        var savedNotices = Check(windows, "Show notifications for saved images");
        var otherNotices = Check(windows, "Show notifications for other events");
        var sounds = Check(windows, "Play a Windows event sound");
        savedNotices.IsChecked = feedback.SavedImageNotifications;
        otherNotices.IsChecked = feedback.TrayNotifications;
        sounds.IsChecked = feedback.EventSounds;
        foreach (var toggle in new[] { savedNotices, otherNotices, sounds })
            toggle.Click += (_, _) =>
            {
                engine.WpfSetFeedback(new FeedbackOptions(otherNotices.IsChecked == true,
                    sounds.IsChecked == true, savedNotices.IsChecked == true));
                Update();
            };
        var integration = Card(windowsPage, "Windows integration",
            "Manage SharpCap’s File Explorer shortcut, startup behavior, and app updates.");
        integration.Children.Add(WpfPages.Button("File Explorer menu…", () => { engine.WpfExplorer(); Update(); }));
        integration.Children.Add(WpfPages.Button("Start at sign-in…", () => { engine.WpfStartup(); Update(); }));
        var updates = WpfPages.Button("Check for updates…");
        updates.Click += async (_, _) =>
        {
            updates.IsEnabled = false;
            try { await engine.WpfUpdate(); Update(); }
            finally { updates.IsEnabled = true; }
        };
        integration.Children.Add(updates);
        var activity = Card(windowsPage, "Recent capture events", "A short, local list of recent results.");
        activity.Children.Add(diagnostics);

        bool updating = false;
        foreach (var toggle in new[] { save, copy, copySaved }) toggle.Click += (_, _) =>
        {
            if (updating) return;
            engine.WpfSetQuick(copy.IsChecked == true, save.IsChecked == true, copySaved.IsChecked == true);
            Update();
        };

        Update();
        status.Text = "Changes marked Apply aren’t saved until you apply them.";
        void Report(string message)
        {
            status.Text = message;
            (W.Automation.Peers.UIElementAutomationPeer.FromElement(status) ??
                W.Automation.Peers.UIElementAutomationPeer.CreatePeerForElement(status))?
                .RaiseAutomationEvent(W.Automation.Peers.AutomationEvents.LiveRegionChanged);
        }
        void Update()
        {
            updating = true;
            var options = engine.WpfOptions;
            save.IsChecked = options.SavePng;
            copy.IsChecked = options.CopyImage;
            copySaved.IsChecked = options.CopySavedImage;
            folder.Text = options.Folder is null ? $"Default: {options.OutputFolder}" : options.OutputFolder;
            var events = engine.WpfDiagnostics;
            diagnostics.Text = events.Length == 0 ? "No recent events." : string.Join(Environment.NewLine, events);
            Report(engine.WpfStatus ?? "Settings updated.");
            updating = false;
        }
    }

    private static void Heading(C.StackPanel parent, string title, int size, W.Automation.AutomationHeadingLevel level)
    {
        var heading = new C.TextBlock { Text = title, FontSize = size, FontWeight = W.FontWeights.SemiBold,
            TextWrapping = W.TextWrapping.Wrap, Margin = new W.Thickness(0, 7, 0, 4) };
        W.Automation.AutomationProperties.SetHeadingLevel(heading, level);
        parent.Children.Add(heading);
    }

    private static Func<HotkeyChord> CreateChord(C.StackPanel body, string title, HotkeyChord chord)
    {
        WpfPages.Heading(body, title, 14);
        var row = new C.StackPanel { Orientation = C.Orientation.Horizontal, Margin = new W.Thickness(0, 0, 0, 9) };
        C.CheckBox Modifier(string name, HotkeyModifiers flag)
        {
            var check = new C.CheckBox { Content = name, IsChecked = chord.Modifiers.HasFlag(flag),
                Margin = new W.Thickness(0, 0, 9, 0), VerticalAlignment = W.VerticalAlignment.Center };
            W.Automation.AutomationProperties.SetName(check, $"{title}: {name}");
            row.Children.Add(check);
            return check;
        }
        var control = Modifier("Ctrl", HotkeyModifiers.Control);
        var shift = Modifier("Shift", HotkeyModifiers.Shift);
        var alt = Modifier("Alt", HotkeyModifiers.Alt);
        var keys = HotkeyChord.AvailableKeys.Select(key => new KeyChoice(key)).ToArray();
        var keyPicker = new C.ComboBox { ItemsSource = keys, SelectedItem = keys.FirstOrDefault(x => x.Key == chord.Key),
            Width = 132 };
        W.Automation.AutomationProperties.SetName(keyPicker, $"{title}: key");
        row.Children.Add(keyPicker);
        body.Children.Add(row);
        return () => new HotkeyChord(
            (control.IsChecked == true ? HotkeyModifiers.Control : 0) |
            (shift.IsChecked == true ? HotkeyModifiers.Shift : 0) |
            (alt.IsChecked == true ? HotkeyModifiers.Alt : 0),
            (keyPicker.SelectedItem as KeyChoice)?.Key ?? System.Windows.Forms.Keys.None);
    }

    private sealed record KeyChoice(System.Windows.Forms.Keys Key)
    {
        public override string ToString() => HotkeyChord.KeyName(Key);
    }

}
