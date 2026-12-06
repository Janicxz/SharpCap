using System.Runtime.InteropServices;
using System.Text.Json;

namespace SharpCap;

internal enum CaptureOutcome
{
    PreviewReady,
    Copied,
    Saved,
    SavedAndCopied,
    SavedCopyFailed,
    CopiedSaveFailed,
    OutputFailed,
    CaptureFailed,
    Cancelled,
    PreviewCopied,
    PreviewCopyFailed,
    UploadCompleted,
    UploadFailed,
    UploadCancelled,
    ShareLinkCopied,
}

internal sealed record FeedbackOptions(bool TrayNotifications = false, bool EventSounds = false,
    bool SavedImageNotifications = true)
{
    internal static string DefaultPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SharpCap", "feedback.json");

    internal static FeedbackOptions Load(string path)
    {
        try
        {
            return JsonSerializer.Deserialize<FeedbackOptions>(File.ReadAllText(path)) ?? new();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            return new();
        }
    }

    internal void Save(string path)
    {
        string fullPath = Path.GetFullPath(path);
        string directory = Path.GetDirectoryName(fullPath)!;
        Directory.CreateDirectory(directory);
        string temporary = Path.Combine(directory, $".feedback-{Guid.NewGuid():N}.tmp");
        try
        {
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                JsonSerializer.Serialize(stream, this);
            File.Move(temporary, fullPath, overwrite: true);
        }
        finally
        {
            File.Delete(temporary);
        }
    }
}

internal readonly record struct FeedbackNotice(string Text, bool Warning);

/// <summary>Records only fixed event labels, with optional throttled notification and audio callbacks.</summary>
internal sealed class CaptureFeedback(TimeProvider? clock = null)
{
    private const int LogCapacity = 30;
    private static readonly TimeSpan FeedbackInterval = TimeSpan.FromSeconds(2);
    private readonly TimeProvider time = clock ?? TimeProvider.System;
    private readonly Queue<(DateTimeOffset At, CaptureOutcome Outcome)> recent = new();
    private long? lastExternalFeedback;

    internal static CaptureOutcome FromQuickActions(QuickCaptureResult actions)
    {
        bool saved = actions.SavedPath is not null;
        return (actions.Copied, saved, actions.CopyError is not null, actions.SaveError is not null) switch
        {
            (true, true, _, _) => CaptureOutcome.SavedAndCopied,
            (true, false, _, true) => CaptureOutcome.CopiedSaveFailed,
            (false, true, true, _) => CaptureOutcome.SavedCopyFailed,
            (true, false, _, false) => CaptureOutcome.Copied,
            (false, true, false, _) => CaptureOutcome.Saved,
            (false, false, false, false) => CaptureOutcome.PreviewReady,
            _ => CaptureOutcome.OutputFailed,
        };
    }

    internal void Record(CaptureOutcome outcome, FeedbackOptions options,
        Action<FeedbackNotice>? showBanner = null, Action<bool>? playSound = null)
    {
        if (recent.Count == LogCapacity) recent.Dequeue();
        recent.Enqueue((time.GetUtcNow(), outcome));
        if (outcome is CaptureOutcome.Cancelled or CaptureOutcome.UploadCancelled)
            return;

        bool saved = outcome is CaptureOutcome.Saved or CaptureOutcome.SavedAndCopied or CaptureOutcome.SavedCopyFailed;
        bool show = (saved ? options.SavedImageNotifications : options.TrayNotifications) && showBanner is not null;
        bool play = options.EventSounds && playSound is not null;
        if (!show && !play)
            return;
        long now = time.GetTimestamp();
        if (lastExternalFeedback is long previous && time.GetElapsedTime(previous, now) < FeedbackInterval)
            return;
        lastExternalFeedback = now;

        var notice = Describe(outcome);
        if (show) TryDeliver(() => showBanner!(notice));
        if (play) TryDeliver(() => playSound!(notice.Warning));
    }

    internal string[] Diagnostics() => recent.Reverse()
        .Select(e => $"{e.At:HH:mm:ss} UTC  {Describe(e.Outcome).Text}").ToArray();

    // Feedback failure must never turn a valid screenshot into a failed capture.
    private static void TryDeliver(Action deliver)
    {
        try { deliver(); }
        catch (Exception ex) when (ex is InvalidOperationException or ExternalException) { }
    }

    private static FeedbackNotice Describe(CaptureOutcome outcome) => outcome switch
    {
        CaptureOutcome.PreviewReady => new("Capture ready in SharpCap.", false),
        CaptureOutcome.Copied => new("Capture copied to the clipboard.", false),
        CaptureOutcome.Saved => new("Image saved.", false),
        CaptureOutcome.SavedAndCopied => new("Image saved and copied to the clipboard.", false),
        CaptureOutcome.SavedCopyFailed => new("Image saved, but clipboard copy failed.", true),
        CaptureOutcome.CopiedSaveFailed => new("Capture copied, but saving failed.", true),
        CaptureOutcome.OutputFailed => new("Capture ready, but the quick action failed.", true),
        CaptureOutcome.CaptureFailed => new("Capture failed.", true),
        CaptureOutcome.Cancelled => new("Capture cancelled.", false),
        CaptureOutcome.PreviewCopied => new("Last image copied to the clipboard.", false),
        CaptureOutcome.PreviewCopyFailed => new("Copying the last image failed.", true),
        CaptureOutcome.UploadCompleted => new("Image uploaded. Link is ready in SharpCap.", false),
        CaptureOutcome.UploadFailed => new("Upload failed.", true),
        CaptureOutcome.UploadCancelled => new("Upload cancelled.", false),
        CaptureOutcome.ShareLinkCopied => new("Share link copied to the clipboard.", false),
        _ => throw new ArgumentOutOfRangeException(nameof(outcome)),
    };
}
