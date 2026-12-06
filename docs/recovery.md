# Recovery and modernization

Two snapshots of the original SharpCap were recovered: a February 2011 development executable and the May 2013 4.34 installer. Both main apps are C# Windows Forms programs built for .NET Framework 3.5. The separate updater included in the 2013 package targets .NET Framework 4.0.

The newer installer is a native self-extractor. Its embedded RAR payload was extracted without starting the installer. ILSpy recovered the main C# code and UI construction, form resources, tray artwork, and companion project code. Both recovered app versions and the four companion projects compiled using the .NET 10 SDK targeting .NET Framework 4.8. The original managed form resource streams were preserved byte-for-byte in those archival builds. That proves compilation, not that the originals still run or that historical upload providers work.

| | 2011 development snapshot | 2013 release 4.34 |
| --- | --- | --- |
| Capture | Full primary screen or selected region, clipboard images, tray, configurable global shortcuts | Retains the capture workflow and adds configurable outlines and screenshot shadows |
| Sharing | Local files and hardwired image-host and FTP uploads | Separate uploader interface, plug-in discovery and a bundled Min.us plug-in |
| Packaging | Loose development executable | Self-extracting installer with dependency DLLs, updater, settings and WAVs |
| UI | WinForms, tray preferences and feedback | Dedicated lower-right notification window |

## What this repository contains

The public code is a new implementation of the original local capture workflow, rather than a verbatim copy of the archived program. It uses .NET 10 Windows Forms and does not depend on old packaged components. The original app executables, installer scripts, artwork and third-party DLLs aren't included. The [Horobox archive](../archive/horobox/README.md) contains the owner-authorized uploader listing and original IUploader interface DLL, separate from the modern app. This keeps the archival recovery separate while ownership and redistribution of old bundled parts are unclear. No license for the historical materials is implied.

An alternate compile-only experiment retargeted the recovered 2013 main app to .NET 10 with replacements for a legacy Web Forms combo-box item and JSON deserialization. That is not the shipped code path. It would still need work on resource and clipboard behavior and a review of the old updater and upload providers. See [Microsoft's WinForms serialization migration notes](https://learn.microsoft.com/dotnet/standard/serialization/binaryformatter-migration-guide/winforms-applications).

## Next milestones

1. Confirm capture, crop, cancellation, clipboard and save on an interactive Windows 11 desktop.
2. Test mixed DPI and display layouts before adding secondary-display capture; consider opt-in Windows hotkeys after the core flow is stable.
3. Produce an x64 test package, then consider a portable release after the interactive checks pass. Keep historical external integrations out unless specifically replaced and verified.
