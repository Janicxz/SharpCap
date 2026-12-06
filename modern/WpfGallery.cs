using W = System.Windows;
using C = System.Windows.Controls;

namespace SharpCap;

internal sealed class WpfGallery : W.Window
{
    private readonly C.ListBox list = new() { MinWidth = 210 };
    private readonly C.Image image = new() { Stretch = W.Media.Stretch.Uniform };
    private readonly C.TextBlock heading = new() { TextWrapping = W.TextWrapping.Wrap };
    private readonly C.TextBlock status = new() { TextWrapping = W.TextWrapping.Wrap };
    private readonly C.Button open;
    private readonly CancellationTokenSource lifetime = new();
    private readonly SemaphoreSlim decoding = new(1, 1);
    private string? folder, verifiedFolder;
    private int scan, selection;
    private string? shown;
    internal string? SelectedPath { get; private set; }

    internal WpfGallery(string? initialFolder)
    {
        folder = initialFolder;
        Title = "SharpCap Screenshot Gallery";
        Width = 830; Height = 530; MinWidth = 570; MinHeight = 390;
        WindowStartupLocation = W.WindowStartupLocation.CenterOwner; ShowInTaskbar = false;
        FontFamily = new W.Media.FontFamily("Segoe UI"); FontSize = 13;
        var dock = new C.DockPanel { Margin = new W.Thickness(16) };
        var top = new C.StackPanel { Margin = new W.Thickness(0, 0, 0, 8) };
        WpfPages.Heading(top, "Screenshot gallery", 22);
        top.Children.Add(heading);
        var buttons = new C.StackPanel { Orientation = C.Orientation.Horizontal };
        var chooseFolder = WpfPages.Button("Choose folder…");
        {
            chooseFolder.Click += async (_, _) =>
            {
                var choose = new Microsoft.Win32.OpenFolderDialog { Title = "Choose a local screenshot folder" };
                if (verifiedFolder is not null) choose.InitialDirectory = verifiedFolder;
                if (choose.ShowDialog(this) != true) return;
                folder = choose.FolderName;
                await Refresh();
            };
            buttons.Children.Add(chooseFolder);
        }
        var refresh = WpfPages.Button("Refresh");
        refresh.Click += async (_, _) => await Refresh();
        buttons.Children.Add(refresh);
        top.Children.Add(buttons);
        C.DockPanel.SetDock(top, C.Dock.Top); dock.Children.Add(top);

        var actions = new C.DockPanel { Margin = new W.Thickness(0, 8, 0, 0) };
        var close = WpfPages.Button("Close");
        close.IsCancel = true;
        C.DockPanel.SetDock(close, C.Dock.Right); actions.Children.Add(close);
        open = WpfPages.Button("Open in SharpCap", SaveSelection);
        open.IsEnabled = false;
        C.DockPanel.SetDock(open, C.Dock.Right); actions.Children.Add(open);
        actions.Children.Add(status);
        C.DockPanel.SetDock(actions, C.Dock.Bottom); dock.Children.Add(actions);

        var content = new C.Grid();
        content.ColumnDefinitions.Add(new C.ColumnDefinition { Width = new W.GridLength(260) });
        content.ColumnDefinitions.Add(new C.ColumnDefinition { Width = new W.GridLength(1, W.GridUnitType.Star) });
        list.Name = "GalleryFiles";
        W.Automation.AutomationProperties.SetName(list, "Saved screenshots");
        list.SelectionChanged += async (_, _) => await Preview();
        list.MouseDoubleClick += (_, _) => SaveSelection();
        list.KeyDown += (_, e) => { if (e.Key == W.Input.Key.Enter) SaveSelection(); };
        content.Children.Add(list);
        var preview = new C.Border { Background = W.SystemColors.ControlDarkDarkBrush,
            Margin = new W.Thickness(9, 0, 0, 0), Padding = new W.Thickness(5), CornerRadius = new W.CornerRadius(7), Child = image };
        W.Automation.AutomationProperties.SetName(image, "Selected screenshot preview");
        C.Grid.SetColumn(preview, 1); content.Children.Add(preview);
        dock.Children.Add(content);
        Content = dock;
        Loaded += async (_, _) => await Refresh();
        Closed += (_, _) => { lifetime.Cancel(); lifetime.Dispose(); };
    }

    private async Task Refresh()
    {
        int request = ++scan;
        ++selection;
        ResetPreview();
        list.Items.Clear();
        heading.Text = folder ?? "No local folder selected.";
        if (folder is not { Length: > 0 } path) { status.Text = "Choose a folder to browse saved screenshots."; return; }
        var token = lifetime.Token;
        status.Text = "Loading…";
        try
        {
            var entries = await Task.Run(() => ScreenshotGallery.List(path, token), token);
            if (request != scan || token.IsCancellationRequested) return;
            verifiedFolder = path;
            foreach (var entry in entries) list.Items.Add(new Row(entry));
            status.Text = entries.Length == 0 ? "No supported images in this folder." : $"{entries.Length} recent images. Select one to preview it.";
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException)
        {
            if (request == scan && !token.IsCancellationRequested)
                status.Text = ex is InvalidDataException ? ex.Message : "Could not read the folder.";
        }
    }

    private async Task Preview()
    {
        int request = ++selection;
        ResetPreview();
        if (list.SelectedItem is not Row row) return;
        var token = lifetime.Token;
        status.Text = "Loading preview…";
        try
        {
            await decoding.WaitAsync(token);
            try
            {
                if (request != selection) return;
                var decoded = await Task.Run(() =>
                {
                    using var thumbnail = ScreenshotGallery.Thumbnail(row.Entry.Path, out var dimensions);
                    return (Source: WpfShell.GetImage(thumbnail), dimensions);
                }, token);
                if (request != selection || token.IsCancellationRequested) return;
                image.Source = decoded.Source;
                status.Text = $"{decoded.dimensions.Width} × {decoded.dimensions.Height} pixels";
                shown = row.Entry.Path;
                open.IsEnabled = true;
            }
            finally { decoding.Release(); }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException)
        {
            if (request == selection && !token.IsCancellationRequested)
                status.Text = ex is InvalidDataException ? ex.Message : "Could not read this image.";
        }
    }

    private void ResetPreview() { image.Source = null; shown = null; open.IsEnabled = false; }
    private void SaveSelection()
    {
        if (shown is null) return;
        SelectedPath = shown;
        DialogResult = true;
    }

    private sealed record Row(GalleryEntry Entry)
    {
        public override string ToString() => Path.GetFileName(Entry.Path);
    }
}
