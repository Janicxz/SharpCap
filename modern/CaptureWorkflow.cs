namespace SharpCap;

/// <summary>Acquires a fresh frame and optionally selects a crop. It never writes files,
/// accesses the clipboard, or opens a window on its own.</summary>
internal sealed class CaptureWorkflow(Func<Rectangle, Bitmap> captureFrame)
{
    internal Bitmap AcquireScreen(Rectangle screenBounds) => captureFrame(screenBounds);

    // selectRegion borrows the captured frame for the duration of the call only.
    // The returned crop is independently owned by the caller.
    internal Bitmap? AcquireRegion(Rectangle screenBounds, Func<Bitmap, Rectangle?> selectRegion)
    {
        using Bitmap capture = captureFrame(screenBounds);
        return selectRegion(capture) is { } selection
            ? CaptureImage.Crop(capture, selection)
            : null;
    }
}
