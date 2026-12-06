using System.Drawing.Imaging;

namespace SharpCap;

internal static class Smoke
{
    public static void Run()
    {
        using var sample = new Bitmap(6, 5, PixelFormat.Format24bppRgb);
        using (var graphics = Graphics.FromImage(sample))
            graphics.Clear(Color.Beige);
        sample.SetPixel(2, 1, Color.DeepPink);
        using Bitmap clipped = CaptureImage.Crop(sample, new Rectangle(2, 1, 2, 3));
        if (clipped.Size != new Size(2, 3) || clipped.GetPixel(0, 0).ToArgb() != Color.DeepPink.ToArgb())
            throw new InvalidDataException("Crop dimensions or pixels did not match.");
        using Bitmap edge = CaptureImage.Crop(sample, new Rectangle(-2, -1, 5, 3));
        if (edge.Size != new Size(3, 2) || edge.GetPixel(2, 1).ToArgb() != Color.DeepPink.ToArgb())
            throw new InvalidDataException("A partially outside crop was not clipped to the image.");

        try
        {
            using var invalid = CaptureImage.Crop(sample, new Rectangle(10, 10, 1, 1));
            throw new InvalidDataException("A completely outside crop was accepted.");
        }
        catch (ArgumentOutOfRangeException)
        {
        }

        VerifyCaptureWorkflow(sample);
        HotkeySmoke.Run();
        DesktopRegionSmoke.Verify();
        ImageImportSmoke.Run();
        GallerySmoke.Verify();
        FeedbackSmoke.Run();
        Task.Run(UploadContractSmoke.RunAsync).GetAwaiter().GetResult();
        Task.Run(LinkShorteningSmoke.RunAsync).GetAwaiter().GetResult();
        UpdateSmoke.Run();
        StartupSmoke.Run();
        Task.Run(ImageHandoffSmoke.Run).GetAwaiter().GetResult();
        string path = Path.Combine(Path.GetTempPath(), $"SharpCap-smoke-{Guid.NewGuid():N}.png");
        try
        {
            CaptureImage.SavePng(sample, path);
            CaptureImage.SavePng(clipped, path);
            using var decoded = new Bitmap(path);
            if (decoded.RawFormat.Guid != ImageFormat.Png.Guid || decoded.Size != clipped.Size ||
                decoded.GetPixel(0, 0).ToArgb() != Color.DeepPink.ToArgb())
                throw new InvalidDataException("PNG dimensions, format or pixels did not round-trip.");

            using var form = new CaptureForm(enableTray: false, loadSettings: false);
            if (form.Handle == IntPtr.Zero)
                throw new InvalidOperationException("The native WinForms window handle could not be created.");
        }
        finally
        {
            File.Delete(path);
        }
    }

    private static void VerifySettingsWindow(CaptureForm form, Bitmap decoded)
    {
        if (form.Controls.Find("SettingsButton", true).SingleOrDefault() is not Button button)
            throw new InvalidDataException("The capture window does not expose a Settings button.");
        form.Show();
        try
        {
            if (form.Controls.Find("MainViews", true).SingleOrDefault() is not TabControl views
                || views.SelectedTab?.Text != "Capture")
                throw new InvalidDataException("SharpCap did not open on its compact capture page.");
            foreach (string name in new[] { "CaptureScreenButton", "CaptureRegionButton", "PasteImageButton",
                "OpenImageButton", "SettingsButton" })
            {
                if (form.Controls.Find(name, true).SingleOrDefault() is not Button command ||
                    !command.Visible || !command.CanSelect || command.Width < 100 || command.Height < 20)
                    throw new InvalidDataException($"The capture page does not expose a usable {name}.");
                Rectangle bounds = command.RectangleToScreen(command.ClientRectangle);
                for (Control? parent = command.Parent; parent is not null; parent = parent.Parent)
                {
                    if (!parent.RectangleToScreen(parent.ClientRectangle).Contains(bounds))
                        throw new InvalidDataException($"{name} is clipped by {parent.GetType().Name}.");
                }
            }

            for (int attempt = 0; attempt < 2; attempt++)
            {
                bool verified = false;
                using var inspect = new System.Windows.Forms.Timer { Interval = 100 };
                inspect.Tick += (_, _) =>
                {
                    inspect.Stop();
                    if (Application.OpenForms.OfType<SettingsWindow>().SingleOrDefault() is not { } settings)
                        return;
                    try
                    {
                        if (settings.Controls.Find("SettingsTabs", true).SingleOrDefault() is TabControl tabs)
                        {
                            var copy = settings.Controls.Find("QuickCopySetting", true).OfType<CheckBox>().Single();
                            verified = settings.Visible && settings.Modal && settings.Owner == form
                                && tabs.TabPages[0].Text == "Capture" && tabs.TabPages[1].Text == "Windows"
                                && copy.Visible && copy.CanSelect && copy.Checked == (attempt > 0);
                            if (attempt == 0) copy.Checked = true;
                            tabs.SelectedIndex = 1;
                            verified &= tabs.TabPages[1].Controls.Find("StartupSetting", true)
                                .OfType<Button>().Any(button => button.Visible && button.CanSelect);
                            tabs.SelectedIndex = 0;
                        }
                    }
                    finally { settings.DialogResult = DialogResult.OK; }
                };
                inspect.Start();
                button.PerformClick();
                if (!verified || !form.Enabled)
                    throw new InvalidDataException("Settings did not open modally, retain a changed option, or return to capture.");
            }
            if (form.MainMenuStrip?.Items.Find("GalleryCommand", true).SingleOrDefault() is not ToolStripMenuItem gallery
                || gallery.ShortcutKeys != (Keys.Control | Keys.G))
                throw new InvalidDataException("The Gallery menu or its shortcut is missing.");
            VerifyHelpMenu(form);
            form.SetPreview(new Bitmap(decoded));
            if (views.SelectedTab?.Text != "Preview" ||
                form.Controls.Find("CapturePreview", true).SingleOrDefault() is not PictureBox { Visible: true })
                throw new InvalidDataException("A new image did not open a visible preview.");
        }
        finally { form.Hide(); }
    }

    private static void VerifyHelpMenu(CaptureForm form)
    {
        if (form.MainMenuStrip?.Items.Find("QuickGuideCommand", true).SingleOrDefault() is not ToolStripMenuItem guide
            || guide.ShortcutKeys != Keys.F1)
            throw new InvalidDataException("The offline help menu or its F1 shortcut is missing.");
        bool verified = false;
        using var inspect = new System.Windows.Forms.Timer { Interval = 100 };
        inspect.Tick += (_, _) =>
        {
            inspect.Stop();
            if (Application.OpenForms.OfType<HelpWindow>().SingleOrDefault() is not { } help)
                return;
            try
            {
                verified = help.Visible && help.Modal && help.Owner == form
                    && help.Controls.Find("QuickGuideText", true).Any(control => control.Visible);
            }
            finally { help.DialogResult = DialogResult.OK; }
        };
        inspect.Start();
        guide.PerformClick();
        if (!verified || !form.Enabled)
            throw new InvalidDataException("The Help menu did not open a usable guide and return to capture.");
    }

    private static void VerifyCaptureWorkflow(Bitmap sample)
    {
        var negativeDisplay = new Rectangle(-1920, -180, sample.Width, sample.Height);
        int captures = 0;
        var workflow = new CaptureWorkflow(bounds =>
        {
            if (bounds != negativeDisplay)
                throw new InvalidDataException("Display coordinates were changed before acquisition.");
            captures++;
            return sample.Clone(new Rectangle(Point.Empty, sample.Size), sample.PixelFormat);
        });

        using Bitmap full = workflow.AcquireScreen(negativeDisplay);
        if (full.Size != sample.Size || full.GetPixel(2, 1).ToArgb() != Color.DeepPink.ToArgb())
            throw new InvalidDataException("The whole frame changed in the workflow.");

        using Bitmap? region = workflow.AcquireRegion(negativeDisplay, frame =>
        {
            if (frame.GetPixel(2, 1).ToArgb() != Color.DeepPink.ToArgb())
                throw new InvalidDataException("The picker did not receive the acquired frame.");
            return new Rectangle(2, 1, 2, 3);
        });
        if (region is null || region.Size != new Size(2, 3) || region.GetPixel(0, 0).ToArgb() != Color.DeepPink.ToArgb())
            throw new InvalidDataException("The cropped frame changed or did not outlive the picker.");

        using Bitmap? cancelled = workflow.AcquireRegion(negativeDisplay, _ => null);
        if (cancelled is not null || captures != 3)
            throw new InvalidDataException("Cancelling the picker must return no output.");
    }
}
