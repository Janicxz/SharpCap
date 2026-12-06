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
        WpfPages.Paragraph(header, "Changes apply as you make them.");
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
        WpfPages.Heading(capture, "Output and shortcuts");
        capture.Children.Add(WpfPages.Button("File format and quality…", () => { engine.WpfOutputOptions(); Update(); }));
        capture.Children.Add(WpfPages.Button("Global hotkeys…", () => { engine.WpfHotkeys(); Update(); }));
        capture.Children.Add(WpfPages.Button("Selection outline…", () => { engine.WpfHighlight(); Update(); }));

        var windows = Page("Windows");
        WpfPages.Heading(windows, "Notifications and integration");
        windows.Children.Add(WpfPages.Button("Notifications and sound…", () => { engine.WpfFeedback(); Update(); }));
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
}
