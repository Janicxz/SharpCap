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
        Width = 590; Height = 595; MinWidth = 455; MinHeight = 420;
        WindowStartupLocation = W.WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;
        Background = WpfPages.Surface; Foreground = WpfPages.Ink;
        FontFamily = new M.FontFamily("Segoe UI"); FontSize = 13;
        var dock = new C.DockPanel { Margin = new W.Thickness(19, 13, 19, 13) };
        var header = new C.StackPanel();
        WpfPages.Heading(header, "Settings", 24);
        WpfPages.Paragraph(header, "Capture and notification toggles apply immediately. Use Apply for output and shortcuts.");
        C.DockPanel.SetDock(header, C.Dock.Top);
        dock.Children.Add(header);
        var footer = new C.DockPanel { Margin = new W.Thickness(0, 6, 0, 0) };
        var close = WpfPages.Button("Close");
        close.IsCancel = true;
        C.DockPanel.SetDock(close, C.Dock.Right);
        footer.Children.Add(close);
        var status = new C.TextBlock { TextWrapping = W.TextWrapping.Wrap, VerticalAlignment = W.VerticalAlignment.Center };
        footer.Children.Add(status);
        C.DockPanel.SetDock(footer, C.Dock.Bottom);
        dock.Children.Add(footer);
        var tabs = new C.TabControl();
        dock.Children.Add(tabs);
        Content = dock;

        C.StackPanel Page(string title)
        {
            var body = new C.StackPanel { Margin = new W.Thickness(14, 8, 14, 8) };
            tabs.Items.Add(new C.TabItem { Header = title, Content = new C.ScrollViewer
                { Content = body, VerticalScrollBarVisibility = C.ScrollBarVisibility.Auto } });
            return body;
        }
        C.CheckBox Check(C.StackPanel body, string title)
        {
            var check = new C.CheckBox { Content = title, Padding = new W.Thickness(4),
                Margin = new W.Thickness(0, 3, 0, 3), VerticalContentAlignment = W.VerticalAlignment.Center };
            body.Children.Add(check);
            return check;
        }

        var capture = Page("Capture");
        WpfPages.Heading(capture, "After capture");
        var save = Check(capture, "Automatically save new captures");
        var copy = Check(capture, "Copy new captures even when not saving");
        var copySaved = Check(capture, "Copy the saved image to the clipboard");
        var folder = new C.TextBlock { TextWrapping = W.TextWrapping.Wrap, Margin = new W.Thickness(0, 7, 0, 1) };
        capture.Children.Add(folder);
        capture.Children.Add(WpfPages.Button("Choose save folder…", () => { engine.WpfChooseFolder(); Update(); }));
        capture.Children.Add(WpfPages.Button("Selection outline…", () => { engine.WpfHighlight(); Update(); }));

        var output = Page("Output");
        WpfPages.Heading(output, "File format and quality");
        var selectedOutput = engine.WpfOptions.Output;
        var format = new C.ComboBox { ItemsSource = Enum.GetValues<ExportFormat>(), SelectedItem = selectedOutput.Format,
            Width = 180, HorizontalAlignment = W.HorizontalAlignment.Left };
        W.Automation.AutomationProperties.SetName(format, "Output format");
        output.Children.Add(format);
        WpfPages.Paragraph(output, "JPEG quality (1–100)");
        var quality = new C.Slider { Minimum = 1, Maximum = 100, Value = selectedOutput.JpegQuality, TickFrequency = 1,
            IsSnapToTickEnabled = true, IsEnabled = selectedOutput.Format == ExportFormat.Jpeg };
        W.Automation.AutomationProperties.SetName(quality, "JPEG quality");
        format.SelectionChanged += (_, _) => quality.IsEnabled = format.SelectedItem is ExportFormat.Jpeg;
        output.Children.Add(quality);
        var shadow = Check(output, "Add a shadow to saved images");
        shadow.IsChecked = selectedOutput.DropShadow;
        output.Children.Add(WpfPages.Button("Apply output options", () =>
        {
            if (format.SelectedItem is not ExportFormat selected) return;
            engine.WpfSetOutput(new ImageExportOptions(selected, (int)quality.Value, shadow.IsChecked == true));
            Update();
        }));

        var shortcuts = Page("Hotkeys");
        WpfPages.Heading(shortcuts, "Global capture shortcuts");
        WpfPages.Paragraph(shortcuts, "If Windows holds the default Print Screen shortcut, SharpCap tries Ctrl+Shift+F10.");
        var initialKeys = engine.WpfHotkeyOptions;
        var enabled = Check(shortcuts, "Enable global hotkeys");
        enabled.IsChecked = initialKeys.Enabled;
        var screen = CreateChord(shortcuts, "Capture full screen", initialKeys.Screen);
        var region = CreateChord(shortcuts, "Capture region", initialKeys.Region);
        shortcuts.Children.Add(WpfPages.Button("Apply shortcuts", () =>
        {
            var value = enabled.IsChecked == true ? new CaptureHotkeyOptions(true, screen(), region())
                : initialKeys with { Enabled = false };
            if (engine.WpfSetHotkeys(value) is { } problem) status.Text = problem;
            else Update();
        }));

        var windows = Page("Windows");
        WpfPages.Heading(windows, "Notifications and sound");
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
        var diagnostics = new C.TextBox { IsReadOnly = true, TextWrapping = W.TextWrapping.Wrap, MaxHeight = 95,
            VerticalScrollBarVisibility = C.ScrollBarVisibility.Auto,
            Text = engine.WpfDiagnostics.Length == 0 ? "No recent events." : string.Join(Environment.NewLine, engine.WpfDiagnostics) };
        W.Automation.AutomationProperties.SetName(diagnostics, "Recent capture events");
        windows.Children.Add(diagnostics);
        WpfPages.Heading(windows, "Windows integration");
        windows.Children.Add(WpfPages.Button("File Explorer menu…", () => { engine.WpfExplorer(); Update(); }));
        windows.Children.Add(WpfPages.Button("Start at sign-in…", () => { engine.WpfStartup(); Update(); }));
        var updates = WpfPages.Button("Check for updates…");
        updates.Click += async (_, _) =>
        {
            updates.IsEnabled = false;
            try { await engine.WpfUpdate(); Update(); }
            finally { updates.IsEnabled = true; }
        };
        windows.Children.Add(updates);

        bool updating = false;
        foreach (var toggle in new[] { save, copy, copySaved }) toggle.Click += (_, _) =>
        {
            if (updating) return;
            engine.WpfSetQuick(copy.IsChecked == true, save.IsChecked == true, copySaved.IsChecked == true);
            Update();
        };

        Update();
        status.Text = string.Empty;
        void Update()
        {
            updating = true;
            var options = engine.WpfOptions;
            save.IsChecked = options.SavePng;
            copy.IsChecked = options.CopyImage;
            copySaved.IsChecked = options.CopySavedImage;
            folder.Text = options.Folder is null ? "No automatic save folder selected." : $"Save folder: {options.Folder}";
            status.Text = engine.WpfStatus;
            updating = false;
        }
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
