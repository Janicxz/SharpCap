# Horobox uploader archive

In the May 2013 SharpCap 4.34 installer, the Horobox uploader implementation is inside `SharpCap.exe`, not a separate Horobox DLL. `Horobox.cs.txt` is the decompiled implementation, with the historical server replaced by an inert placeholder and the line that logged the username and password removed. It is an archival source listing, not a working plug-in.

`IUploader.dll` is the unchanged companion interface from the same installer; `IUploader.cs` shows its small WinForms-oriented contract. The assembly contains the interface, not the Horobox network implementation. Its original checksum is recorded alongside it. The Min.us DLL with embedded service configuration and third-party libraries are excluded.

The modern app does not load or package these files. Do not copy them into the portable build or enter real credentials in the historical client.
