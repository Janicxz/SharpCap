namespace SharpCap;

internal static class FeedbackSmoke
{
    internal static void Run()
    {
        const string privatePath = @"C:\private\personal.png";
        const string privateDetail = "https://private.example/auth?token=secret";
        var both = new FeedbackOptions(true, true);
        var clock = new TestClock();
        var feedback = new CaptureFeedback(clock);
        var notices = new List<FeedbackNotice>();
        var sounds = new List<bool>();
        var full = new QuickCaptureResult(true, privatePath, null, null);
        var partial = new QuickCaptureResult(false, privatePath, privateDetail, null);

        Check(CaptureFeedback.FromQuickActions(full) == CaptureOutcome.SavedAndCopied, "Success classification.");
        Check(CaptureFeedback.FromQuickActions(partial) == CaptureOutcome.SavedCopyFailed, "Partial classification.");
        Check(CaptureFeedback.FromQuickActions(new(true, null, null, privateDetail)) == CaptureOutcome.CopiedSaveFailed, "Reverse partial classification.");
        Check(CaptureFeedback.FromQuickActions(new(false, null, null, null)) == CaptureOutcome.PreviewReady, "Preview classification.");
        Check(CaptureFeedback.FromQuickActions(new(false, null, privateDetail, privateDetail)) == CaptureOutcome.OutputFailed, "Output failure classification.");

        feedback.Record(CaptureOutcome.SavedAndCopied, new(), notices.Add, sounds.Add);
        Check(notices.Count == 0 && sounds.Count == 0, "Default preferences must be silent.");
        feedback.Record(CaptureOutcome.Cancelled, both, notices.Add, sounds.Add);
        Check(notices.Count == 0 && sounds.Count == 0, "Cancellation must be silent.");
        feedback.Record(CaptureFeedback.FromQuickActions(partial), both, notices.Add, sounds.Add);
        Check(notices is [{ Warning: true }] && sounds is [true], "Partial outcome must warn exactly once.");
        feedback.Record(CaptureOutcome.Copied, both, notices.Add, sounds.Add);
        Check(notices.Count == 1 && sounds.Count == 1, "Rapid captures must not spam feedback.");
        clock.Advance();
        feedback.Record(CaptureOutcome.Copied, new(true, false), notices.Add, sounds.Add);
        Check(notices is [{ Warning: true }, { Warning: false }] && sounds.Count == 1, "Banner must work without app sound.");
        clock.Advance();
        feedback.Record(CaptureOutcome.Saved, new(false, true), notices.Add, sounds.Add);
        Check(notices.Count == 2 && sounds is [true, false], "Sound must work without a banner.");

        var shareFeedback = new CaptureFeedback(clock);
        var shareBanners = new List<FeedbackNotice>();
        shareFeedback.Record(CaptureOutcome.UploadCancelled, both, shareBanners.Add);
        Check(shareBanners.Count == 0, "Cancelled uploads must be silent.");
        shareFeedback.Record(CaptureOutcome.UploadCompleted, both, shareBanners.Add);
        Check(shareBanners is [{ Warning: false }] &&
            shareFeedback.Diagnostics().Any(line => line.EndsWith("Upload cancelled.", StringComparison.Ordinal)),
            "Upload feedback should record only a categorized outcome.");
        string history = string.Join("\n", feedback.Diagnostics());
        Check(history.Contains("Capture cancelled.", StringComparison.Ordinal), "Cancellation should be logged.");
        Check(!history.Contains(privatePath, StringComparison.Ordinal) && !history.Contains(privateDetail, StringComparison.Ordinal)
            && !string.Join("\n", notices).Contains("private", StringComparison.Ordinal), "Feedback exposed private data.");

        clock.Advance();
        feedback.Record(CaptureOutcome.Copied, both, _ => throw new InvalidOperationException(), sounds.Add);
        Check(sounds.Count == 3, "A failed banner must not prevent the independent sound.");
        for (int i = 0; i < 50; i++) feedback.Record(CaptureOutcome.PreviewReady, new());
        Check(feedback.Diagnostics().Length == 30, "The session history is not bounded.");

        string folder = Path.Combine(Path.GetTempPath(), $"SharpCap-feedback-smoke-{Guid.NewGuid():N}");
        string path = Path.Combine(folder, "feedback.json");
        try
        {
            Check(FeedbackOptions.Load(path) == new FeedbackOptions(), "Missing options must be off.");
            both.Save(path);
            Check(FeedbackOptions.Load(path) == both, "Feedback options did not persist.");
            File.WriteAllText(path, "{bad json");
            Check(FeedbackOptions.Load(path) == new FeedbackOptions(), "Invalid options must default to off.");
        }
        finally
        {
            if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
        }
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidDataException(message);
    }

    private sealed class TestClock : TimeProvider
    {
        private long ticks;
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp() => ticks;
        public override DateTimeOffset GetUtcNow() => DateTimeOffset.UnixEpoch.AddTicks(ticks);
        internal void Advance() => ticks += TimeSpan.FromSeconds(3).Ticks;
    }
}
