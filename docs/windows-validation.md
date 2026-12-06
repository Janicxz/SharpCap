# Windows validation

From a clean checkout, build with the .NET 10 SDK and run the smoke command from the README. A passing test prints `SharpCap smoke: PASS` and exits with code 0. Keep native Windows smoke results separate from a Linux cross-build.

The initial revival passed its native smoke test on Windows 11 with the .NET Desktop Runtime 10.0.15. This verified a real WinForms window handle, crop geometry and PNG pixels; it did not capture the desktop or test the clipboard.

The packaged test also runs `SharpCap.exe --desktop-smoke-test` from the extracted ZIP on a Windows desktop. It displays a synthetic color chart, captures only the chart interior, verifies all its pixels, and checks that they survive PNG export and reopening. The test stops rather than saving a screenshot if the chart cannot be verified. No personal desktop images are recorded or attached.

CI also runs `--quick-capture-smoke-test` from the extracted ZIP to exercise the real Windows clipboard and quick PNG output. That mode replaces and then clears clipboard contents; run it only in an isolated test session. It checks default save/copy/notification routing, explicit opt-outs, settings round trip, unique saves and whether copy and save still work independently when one fails.

## Interactive check

Use an ordinary Windows account with no admin rights. Open a simple high-contrast test image or blank Paint canvas. Don't use private desktop contents in test fixtures or screenshots attached to issues.

1. Launch SharpCap. Capture the primary screen. The preview should show the test canvas without the SharpCap capture window in the foreground.
2. Capture a small area including a known boundary. Inspect the preview for correct crop and dimensions. Repeat by dragging in the opposite direction and press Esc on a new selection; Esc should leave the old preview unchanged.
3. Copy the preview and paste into Paint. Copy a new image from Paint, select **Paste image**, and verify the preview updates. Copy plain text instead and confirm that **Paste image** doesn't discard the old image.
4. Save as PNG to a writable test directory and reopen it in Paint. Try overwriting only the test file and compare dimensions and pixels.
5. Set both **After capture** actions, capture a region, and paste into Paint. Check the PNG in the chosen folder. Cancel the next capture, then restart SharpCap to verify the settings persist.
6. Minimize to tray, reopen it there, and repeat capture from the menu. Quit and verify the tray entry is gone.
7. Repeat at 100% and 150% scaling. Record Windows version and display configuration when reporting a mismatch.

## Hands-on parity checks beyond CI

- **Settings:** Open **Settings…** from the main window and from the tray. Check that the **Capture** and **Windows** tabs contain the preferences, that child dialogs appear on top, and that Esc closes Settings without closing the capture window.
- **Shortcuts:** Enable both global hotkeys and press them while Notepad is focused. Check changes and conflicts, then disable them and confirm the same keys no longer capture anything.
- **Window and display selection:** Use monitors on different scaling, with one on the left of the primary display. Capture each direction across the boundary, click a highlighted frontmost window, and cancel with Esc and right-click. Compare where the highlight appeared with the resulting pixels. Don't use private screen content as a fixture.
- **File handoff:** Add the Explorer entry and open a test PNG with Unicode and spaces while SharpCap is already in the tray. Check that the existing window opens without a second instance and that no quick actions fire. Remove the entry and confirm it is gone.
- **Feedback:** With “Do not disturb” off, opt into banners and sounds independently. Capture from the tray, verify that feedback doesn't steal focus, and make sure cancellation stays quiet. Confirm no paths, links or credentials appear in diagnostics.
- **Sharing:** Use a test image and a service you control, rather than a personal screenshot. Check that upload and optional shortening are deliberate, the clipboard changes only when asked, and a failed shortener leaves the original link intact.
- **Sign-in and install:** Use a disposable Windows account for the opt-in startup cycle, the per-user installer, its upgrade, and uninstall. Use the published checksums before opening the downloaded files. The hosted install tests do not verify a real user's shell preferences or logon behavior.
