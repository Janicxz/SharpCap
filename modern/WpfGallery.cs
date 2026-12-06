using W = System.Windows;
using C = System.Windows.Controls;
using M = System.Windows.Media;

namespace SharpCap;

internal sealed class WpfGallery : W.Window
{
    private readonly C.ListBox list = new() { MinWidth = 160, Padding = new W.Thickness(4) };
    private readonly C.Image image = new() { Stretch = M.Stretch.Uniform };
    private readonly C.TextBlock heading = new() { TextTrimming = W.TextTrimming.CharacterEllipsis };
    private readonly C.TextBlock status = new() { TextWrapping = W.TextWrapping.Wrap, VerticalAlignment = W.VerticalAlignment.Center };
    private readonly C.TextBlock detail = new() { TextWrapping = W.TextWrapping.Wrap };
    private readonly C.TextBlock hint = new()
    {
        Text = "Select a screenshot to preview it", HorizontalAlignment = W.HorizontalAlignment.Center,
        VerticalAlignment = W.VerticalAlignment.Center, Foreground = W.SystemColors.GrayTextBrush,
        TextWrapping = W.TextWrapping.Wrap
    };
    private readonly C.Button open;
    private readonly SemaphoreSlim decoding = new(1, 1);
    private CancellationTokenSource? activeScan;
    private CancellationTokenSource? activeSelection;
    private C.ScrollViewer? scroll;
    private C.ScrollContentPresenter? viewportHost;
    private bool tileWorker;
    private bool tileScanQueued;
    private bool closed;
    private bool openWhenReady;
    private string? folder, verifiedFolder;
    private string? shown;
    internal string? SelectedPath { get; private set; }

    internal WpfGallery(string? initialFolder)
    {
        folder = initialFolder;
        Title = "SharpCap Screenshot Gallery";
        Width = 990; Height = 620; MinWidth = 610; MinHeight = 380;
        WindowStartupLocation = W.WindowStartupLocation.CenterOwner; ShowInTaskbar = false;
        FontFamily = new M.FontFamily("Segoe UI"); FontSize = 13;
        Background = W.SystemColors.ControlBrush;
        var dock = new C.DockPanel { Margin = new W.Thickness(18) };
        var top = new C.DockPanel { Margin = new W.Thickness(0, 0, 0, 14) };
        var buttons = new C.StackPanel { Orientation = C.Orientation.Horizontal, VerticalAlignment = W.VerticalAlignment.Center };
        var chooseFolder = WpfPages.Button("Choose folder…");
        Identify(chooseFolder, "GalleryChooseFolder", "Choose screenshot folder");
        chooseFolder.Click += async (_, _) =>
        {
            var choose = new Microsoft.Win32.OpenFolderDialog { Title = "Choose a local screenshot folder" };
            if (verifiedFolder is not null) choose.InitialDirectory = verifiedFolder;
            if (choose.ShowDialog(this) != true) return;
            folder = choose.FolderName;
            await Refresh();
        };
        buttons.Children.Add(chooseFolder);
        var refresh = WpfPages.Button("Refresh");
        Identify(refresh, "GalleryRefresh", "Refresh screenshots");
        refresh.Click += async (_, _) => await Refresh();
        buttons.Children.Add(refresh);
        C.DockPanel.SetDock(buttons, C.Dock.Right); top.Children.Add(buttons);
        var title = new C.StackPanel { VerticalAlignment = W.VerticalAlignment.Center, Margin = new W.Thickness(0, 0, 12, 0) };
        WpfPages.Heading(title, "Screenshot gallery", 25);
        title.Children.Add(heading);
        top.Children.Add(title);
        C.DockPanel.SetDock(top, C.Dock.Top); dock.Children.Add(top);

        var actions = new C.DockPanel { Margin = new W.Thickness(0, 12, 0, 0) };
        var close = WpfPages.Button("Close");
        close.IsCancel = true;
        C.DockPanel.SetDock(close, C.Dock.Right); actions.Children.Add(close);
        open = WpfPages.Button("Open in SharpCap", SaveSelection);
        Identify(open, "GalleryOpen", "Open selected screenshot in SharpCap");
        open.IsEnabled = false;
        C.DockPanel.SetDock(open, C.Dock.Right); actions.Children.Add(open);
        actions.Children.Add(status);
        C.DockPanel.SetDock(actions, C.Dock.Bottom); dock.Children.Add(actions);

        var content = new C.Grid();
        content.ColumnDefinitions.Add(new C.ColumnDefinition { Width = new W.GridLength(5, W.GridUnitType.Star), MinWidth = 160 });
        content.ColumnDefinitions.Add(new C.ColumnDefinition { Width = new W.GridLength(4, W.GridUnitType.Star), MinWidth = 160 });
        Identify(list, "GalleryFiles", "Saved screenshots");
        list.ItemsPanel = new C.ItemsPanelTemplate(new W.FrameworkElementFactory(typeof(C.WrapPanel)));
        C.ScrollViewer.SetHorizontalScrollBarVisibility(list, C.ScrollBarVisibility.Disabled);
        C.ScrollViewer.SetVerticalScrollBarVisibility(list, C.ScrollBarVisibility.Auto);
        C.ScrollViewer.SetCanContentScroll(list, false);
        list.SelectionChanged += async (_, _) => await Preview();
        list.SizeChanged += (_, _) => QueueTiles();
        list.AddHandler(C.ScrollViewer.ScrollChangedEvent, new C.ScrollChangedEventHandler((_, _) => QueueTiles()));
        list.MouseDoubleClick += (_, e) =>
        {
            if (C.ItemsControl.ContainerFromElement(list, e.OriginalSource as W.DependencyObject) is Tile tile &&
                ReferenceEquals(list.SelectedItem, tile)) OpenTile(tile);
        };
        list.KeyDown += (_, e) =>
        {
            if (e.Key == W.Input.Key.Enter && list.SelectedItem is Tile tile) { e.Handled = true; OpenTile(tile); }
        };
        content.Children.Add(list);

        var preview = new C.DockPanel();
        var previewTitle = new C.TextBlock { Text = "Preview", FontSize = 16, FontWeight = W.FontWeights.SemiBold };
        C.DockPanel.SetDock(previewTitle, C.Dock.Top); preview.Children.Add(previewTitle);
        C.DockPanel.SetDock(detail, C.Dock.Bottom); preview.Children.Add(detail);
        var frame = new C.Grid { Background = W.SystemColors.ControlBrush, Margin = new W.Thickness(0, 6, 0, 8), ClipToBounds = true };
        Identify(image, "GalleryPreview", "Selected screenshot preview");
        frame.Children.Add(image);
        frame.Children.Add(hint);
        preview.Children.Add(frame);
        var previewPanel = new C.Border { Background = W.SystemColors.WindowBrush, BorderBrush = W.SystemColors.ActiveBorderBrush,
            BorderThickness = new W.Thickness(1), Margin = new W.Thickness(12, 0, 0, 0), Padding = new W.Thickness(12),
            CornerRadius = new W.CornerRadius(8), Child = preview };
        C.Grid.SetColumn(previewPanel, 1); content.Children.Add(previewPanel);
        dock.Children.Add(content);
        Content = dock;
        Loaded += async (_, _) => { list.ApplyTemplate(); scroll = FindScroll(list); await Refresh(); };
        Closed += (_, _) => { closed = true; Cancel(ref activeSelection); Cancel(ref activeScan); };
    }

    private async Task Refresh()
    {
        Cancel(ref activeScan);
        Cancel(ref activeSelection);
        if (closed) return;
        var source = activeScan = new CancellationTokenSource();
        var token = source.Token;
        ResetPreview();
        list.Items.Clear();
        scroll?.ScrollToHome();
        heading.Text = folder ?? "No local folder selected.";
        heading.ToolTip = folder;
        if (folder is not { Length: > 0 } path) { status.Text = "Choose a folder to browse saved screenshots."; return; }
        status.Text = "Reading screenshot folder…";
        try
        {
            var entries = await Task.Run(() => ScreenshotGallery.List(path, token), token);
            if (token.IsCancellationRequested) return;
            verifiedFolder = path;
            foreach (var entry in entries) list.Items.Add(new Tile(entry));
            status.Text = entries.Length == 0 ? "No supported images in this folder." : $"{entries.Length} recent screenshots";
            QueueTiles();
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (IOException ex) when (ex is DirectoryNotFoundException or FileNotFoundException)
        {
            if (!token.IsCancellationRequested)
                status.Text = "No folder here yet. Save a screenshot or choose another folder.";
        }
        catch (Exception ex) when (ExpectedReadError(ex))
        {
            if (!token.IsCancellationRequested)
                status.Text = ex is InvalidDataException ? ex.Message : "Could not read the folder.";
        }
    }

    private void QueueTiles()
    {
        if (tileScanQueued || tileWorker || closed) return;
        tileScanQueued = true;
        Dispatcher.BeginInvoke(W.Threading.DispatcherPriority.Background, new Action(async () =>
        {
            tileScanQueued = false;
            if (closed || tileWorker || activeScan is null) return;
            tileWorker = true;
            var token = activeScan.Token;
            try
            {
                while (!token.IsCancellationRequested && VisibleTile() is Tile tile)
                {
                    tile.Attempted = true;
                    try
                    {
                        var thumbnail = await Decode(tile, false, token);
                        if (!token.IsCancellationRequested) tile.SetThumbnail(thumbnail);
                    }
                    catch (Exception ex) when (ExpectedReadError(ex))
                    {
                        if (!token.IsCancellationRequested) tile.ShowUnavailable();
                    }
                }
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { }
            finally
            {
                tileWorker = false;
                // A refresh may have completed while a previous folder's decode finished.
                if (token.IsCancellationRequested) QueueTiles();
            }
        }));
    }

    private Tile? VisibleTile()
    {
        scroll ??= FindScroll(list);
        if (scroll is null || !scroll.IsLoaded || !scroll.IsArrangeValid || scroll.ViewportHeight <= 0 ||
            scroll.ViewportWidth <= 0) return null;
        viewportHost ??= FindVisual<C.ScrollContentPresenter>(scroll);
        if (viewportHost is null || !viewportHost.IsArrangeValid) return null;
        var viewport = new W.Rect(viewportHost.RenderSize);
        foreach (Tile tile in list.Items)
        {
            if (tile.Attempted || !tile.IsLoaded || !tile.IsArrangeValid ||
                !viewportHost.IsAncestorOf(tile)) continue;
            var bounds = tile.TransformToAncestor(viewportHost).TransformBounds(new W.Rect(tile.RenderSize));
            if (viewport.IntersectsWith(bounds)) return tile;
        }
        return null;
    }

    private async Task Preview()
    {
        Cancel(ref activeSelection);
        ResetPreview();
        if (closed || list.SelectedItem is not Tile tile) return;
        var source = activeSelection = new CancellationTokenSource();
        var token = source.Token;
        hint.Text = "Loading preview…";
        detail.Text = tile.FileName;
        try
        {
            var decoded = await Decode(tile, true, token);
            if (token.IsCancellationRequested) return;
            image.Source = decoded.Source;
            hint.Visibility = W.Visibility.Collapsed;
            detail.Text = $"{tile.FileName}\n{decoded.Dimensions.Width} × {decoded.Dimensions.Height} pixels";
            shown = tile.Entry.Path;
            open.IsEnabled = true;
            if (openWhenReady) SaveSelection();
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception ex) when (ExpectedReadError(ex))
        {
            if (!token.IsCancellationRequested)
            {
                openWhenReady = false;
                hint.Text = ex is InvalidDataException ? ex.Message : "Could not read this image.";
            }
        }
    }

    private async Task<Decoded> Decode(Tile tile, bool preview, CancellationToken token)
    {
        await decoding.WaitAsync(token);
        try
        {
            return await Task.Run(() =>
            {
                token.ThrowIfCancellationRequested();
                if (preview)
                {
                    using var thumbnail = ScreenshotGallery.Thumbnail(tile.Entry.Path, out var dimensions);
                    return new Decoded(WpfShell.GetImage(thumbnail), dimensions);
                }
                using var original = ScreenshotGallery.Open(tile.Entry.Path);
                token.ThrowIfCancellationRequested();
                double scale = Math.Min(1, Math.Min(144d / original.Width, 90d / original.Height));
                using var small = new Bitmap(original, Math.Max(1, (int)(original.Width * scale)), Math.Max(1, (int)(original.Height * scale)));
                return new Decoded(WpfShell.GetImage(small), original.Size);
            }, token);
        }
        finally { decoding.Release(); }
    }

    private void ResetPreview()
    {
        openWhenReady = false;
        image.Source = null;
        shown = null;
        open.IsEnabled = false;
        hint.Text = "Select a screenshot to preview it";
        hint.Visibility = W.Visibility.Visible;
        detail.Text = "";
    }

    private void OpenTile(Tile tile)
    {
        if (shown == tile.Entry.Path) SaveSelection();
        else if (activeSelection is not null && hint.Text == "Loading preview…") openWhenReady = true;
    }

    private void SaveSelection()
    {
        if (shown is null) return;
        SelectedPath = shown;
        DialogResult = true;
    }

    private static void Cancel(ref CancellationTokenSource? source)
    {
        var old = source;
        source = null;
        old?.Cancel();
        old?.Dispose();
    }

    private static C.ScrollViewer? FindScroll(W.DependencyObject root) => FindVisual<C.ScrollViewer>(root);

    private static T? FindVisual<T>(W.DependencyObject root) where T : W.DependencyObject
    {
        if (root is T match) return match;
        for (int i = 0; i < M.VisualTreeHelper.GetChildrenCount(root); i++)
            if (FindVisual<T>(M.VisualTreeHelper.GetChild(root, i)) is { } child) return child;
        return null;
    }

    private static bool ExpectedReadError(Exception ex) =>
        ex is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException or
        System.Runtime.InteropServices.ExternalException;

    private static void Identify(W.FrameworkElement element, string id, string label)
    {
        element.Name = id;
        W.Automation.AutomationProperties.SetAutomationId(element, id);
        W.Automation.AutomationProperties.SetName(element, label);
    }

    private sealed record Decoded(M.ImageSource Source, System.Drawing.Size Dimensions);

    private sealed class Tile : C.ListBoxItem
    {
        private readonly C.Image thumbnail = new() { Stretch = M.Stretch.Uniform };
        private readonly C.TextBlock placeholder;

        internal Tile(GalleryEntry entry)
        {
            Entry = entry;
            FileName = Path.GetFileName(entry.Path);
            W.Automation.AutomationProperties.SetName(this, FileName);
            Margin = new W.Thickness(3);
            Padding = new W.Thickness(3);
            ToolTip = FileName;
            Width = 143;
            var panel = new C.StackPanel();
            var frame = new C.Grid { Height = 83, Background = W.SystemColors.ControlBrush };
            frame.Children.Add(thumbnail);
            placeholder = new C.TextBlock
            {
                Text = Path.GetExtension(FileName).TrimStart('.').ToUpperInvariant(),
                Foreground = W.SystemColors.GrayTextBrush, HorizontalAlignment = W.HorizontalAlignment.Center,
                VerticalAlignment = W.VerticalAlignment.Center
            };
            frame.Children.Add(placeholder);
            panel.Children.Add(frame);
            panel.Children.Add(new C.TextBlock { Text = FileName, TextTrimming = W.TextTrimming.CharacterEllipsis,
                FontWeight = W.FontWeights.SemiBold, Margin = new W.Thickness(1, 5, 1, 0) });
            panel.Children.Add(new C.TextBlock { Text = entry.WrittenUtc.ToLocalTime().ToString("g"),
                FontSize = 11, Margin = new W.Thickness(1, 1, 1, 1) });
            Content = panel;
        }

        internal GalleryEntry Entry { get; }
        internal string FileName { get; }
        internal bool Attempted { get; set; }

        internal void SetThumbnail(Decoded decoded)
        {
            thumbnail.Source = decoded.Source;
            placeholder.Visibility = W.Visibility.Collapsed;
        }

        internal void ShowUnavailable() => placeholder.Text = "No thumbnail";

        public override string ToString() => FileName;
    }
}
