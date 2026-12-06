# SharpCap

SharpCap is a small **Windows screenshot tool**. Grab your primary screen or drag out a region, preview the image, then copy it to the clipboard or save a PNG. It started life as a screenshot uploader in 2011; this revival starts with the part that still works great without the internet.

This is a separate project from the astronomy application of the same name.

## Download

From the [latest Windows x64 release](https://github.com/Janicxz/SharpCap/releases/latest), choose the per-user **Setup.exe** or extract the portable ZIP and open **SharpCap.exe**. Both include the runtime; the ZIP does not install anything. The main window, Settings, Gallery and Quick guide use WPF. Run SharpCap.exe with the `--winforms` flag to open the legacy shell for troubleshooting. The region picker and upload dialog still use the existing Windows Forms components while the migration continues. The installer does not need administrator access by default. These builds are not code-signed; check the published SHA-256 before running a download.

Pull requests produce downloadable test builds in the Windows Actions run. A successful merge publishes the tested installer and ZIP with their SHA-256 checksums.

## Quick start

The compact **Capture** tab puts region and full-screen capture first. A capture or imported image opens the **Preview** tab, where you can copy, save, or upload it. **Settings…** opens a separate window for capture preferences and Windows options. You can also reach it from the File menu or tray. Open **Help → Quick guide**, or press **F1**, for offline help.

Build on Windows with the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0):

```powershell
dotnet run --project modern/SharpCap.csproj -c Release
```

- Fresh installs enable **PrtSc (Print Screen)** for a region and **Ctrl+Shift+F9** for the primary screen. If Windows or another app holds Print Screen, SharpCap tries **Ctrl+Shift+F10** instead and shows the active fallback. **Settings → Hotkeys** lets you change or disable shortcuts. Saved preferences are kept.
- **Capture full screen** grabs the primary display.
- **Capture region** lets you drag across displays or click a highlighted window to crop its visible area. Press **Esc** or right-click to cancel. **Settings → Capture → Selection outline…** changes the selection outline.
- Under **Settings → Capture**, turn on **Copy image after capture** and/or **Save after capture**. New captures are saved in **Pictures → SharpCap** unless you choose another folder. They get unique filenames without a Save As dialog. Those two options start off. **Copy saved image to clipboard** is on by default and copies the exported version after Save As or a successful automatic save. Turn it off under **Settings → Capture** if you want to keep your clipboard unchanged when saving.
- **File → Open image…** or drag a local PNG/JPEG into the window. From the command line, use `SharpCap.exe --open "C:\Pictures\image.png"`. Opening an image does not run any quick capture actions. New image launches forward to the active same-account SharpCap window. **Settings → Windows → Explorer menu…** lets packaged builds add or remove a per-user **Open in SharpCap** entry for PNG/JPEG files.
- **Capture → Paste image** imports an image already on the Windows clipboard. **Copy image** puts the current preview on the clipboard.
- **Save as…** saves the current preview using the format set in **Settings → Output**. PNG is the default. JPEG offers a quality slider, and BMP, GIF and TIFF are also available. Shadows only affect exported files. **File → Open output folder** opens the selected quick-save location.
- **Settings → Windows** lets you disable Windows notifications for saved images or opt into other messages and sounds. Windows decides whether to display a banner, including when Do Not Disturb is on. The session diagnostics list reports only capture outcomes, not filenames, clipboard contents, or screenshots.
- **Gallery** (also **Ctrl+G**) shows thumbnails of saved PNG, JPEG, BMP, GIF and TIFF images. It starts in the last local folder SharpCap saved to, or the configured output folder (Pictures → SharpCap by default). Choose a different local folder without changing capture settings. Select an image to preview it or open it in SharpCap. The gallery shows up to 300 of the newest images, without scanning subfolders or uploading anything.
- **Upload…** is for a compatible HTTPS endpoint you configure yourself. SharpCap sends only the preview, only after you click Upload. [Endpoint requirements](docs/upload.md) describe the request and response.
- **Minimize to tray** hides the window but keeps quick actions available. A successful tray capture with a quick action enabled leaves the window hidden. Closing the window quits the app.

Capture and clipboard access happen only when you choose capture, paste, copy, or save with the corresponding clipboard setting enabled. The opt-in quick actions run only after a successful screen or region capture, never on a cancelled selection or when pasting an existing image. There is no default upload service, automatic updater or keyboard hook. Global shortcuts are explicitly registered with Windows. **Settings → Windows → Check for updates…** contacts GitHub only when clicked and never downloads or installs a build on its own. **Settings → Windows → Windows startup…** can explicitly opt the current Windows account into opening SharpCap at sign-in, or turn it off again. Current limitations include the full-screen button targeting the primary display and no guarantee of capturing protected video, exclusive fullscreen apps, hidden window content, or the Windows secure desktop.

## Build and test

```powershell
dotnet build modern/SharpCap.csproj -c Release
dotnet run --project modern/SharpCap.csproj -c Release --no-build -- --smoke-test
```

The smoke test checks synthetic image cropping, PNG writing/replacement/reopening, and creation of a native WinForms window handle. It does not record desktop contents or alter the clipboard. See the [Windows validation checklist](docs/windows-validation.md) for what still needs a hands-on test.

[Recovery notes and modernization plan](docs/recovery.md) explain what came back from the two original builds and why this version doesn't bundle the recovered third-party files.

The [4.34 feature parity tracker](docs/feature-parity.md) documents the remaining gaps and planned modern replacements.
