# SharpCap

SharpCap is a small **Windows screenshot tool**. Grab your primary screen or drag out a region, preview the image, then copy it to the clipboard or save a PNG. It started life as a screenshot uploader in 2011; this revival starts with the part that still works great without the internet.

This is a separate project from the astronomy application of the same name.

## Download

Grab the [latest Windows x64 ZIP](https://github.com/Janicxz/SharpCap/releases/latest), extract the whole folder, and open **SharpCap.exe**. The runtime comes with it; no installer required.

Pull requests produce a downloadable test build in the Windows Actions run. Once a PR is merged, the tested ZIP and its SHA-256 checksum are published under Releases.

## Quick start

Build on Windows with the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0):

```powershell
dotnet run --project modern/SharpCap.csproj -c Release
```

- **Capture screen** grabs the primary display.
- **Capture region** lets you drag out a rectangle on the primary display. Press **Esc** to cancel.
- **Paste image** imports an image already on the Windows clipboard. **Copy image** puts the current preview on the clipboard.
- **Save PNG…** saves the current preview to a location you choose.
- **Minimize to tray** hides the window but keeps quick actions available. Closing the window quits the app.

Capture and clipboard access happen only when you choose those commands. There is no account, upload, auto-update, autorun, global input hook, or installer. Current limitations include primary-display capture only and no guarantee of capturing protected video, exclusive fullscreen apps, or the Windows secure desktop.

## Build and test

```powershell
dotnet build modern/SharpCap.csproj -c Release
dotnet run --project modern/SharpCap.csproj -c Release --no-build -- --smoke-test
```

The smoke test checks synthetic image cropping, PNG writing/replacement/reopening, and creation of a native WinForms window handle. It does not record desktop contents or alter the clipboard. See the [Windows validation checklist](docs/windows-validation.md) for what still needs a hands-on test.

[Recovery notes and modernization plan](docs/recovery.md) explain what came back from the two original builds and why this version doesn't bundle the recovered third-party files.
