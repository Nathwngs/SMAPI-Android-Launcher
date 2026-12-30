namespace ModAnalyzer;

/// <summary>
/// Platform-neutral snapshot of an Android ApplicationExitInfo record (API 30+).
/// Reason values match android.app.ApplicationExitInfo.REASON_* constants.
/// </summary>
public sealed record ProcessExitRecord(
    int ReasonCode,
    long TimestampUtcMs,
    long PssKb,
    long RssKb,
    string? Description);

public enum CrashExitKind
{
    LowMemoryOom,
    NativeCrash,
    AppCrash,
    AnrFreeze,
    ExcessiveResourceKill
}

public sealed record ProcessCrashSummary(
    CrashExitKind Kind,
    long TimestampUtcMs,
    long MemoryMb,
    string Title,
    string Explanation,
    string SuggestedAction,
    string? RawDescription);

/// <summary>
/// Classifies Android ApplicationExitInfo records to surface silent crashes (OOM/LMK, native crashes, ANR)
/// that leave zero errors in SMAPI-latest.txt.
/// </summary>
public static class ProcessExitAnalyzer
{
    // Android android.app.ApplicationExitInfo constants (API 30+)
    public const int ReasonExitSelf = 1;
    public const int ReasonSignaled = 2;
    public const int ReasonLowMemory = 3;
    public const int ReasonCrash = 4;
    public const int ReasonCrashNative = 5;
    public const int ReasonAnr = 6;
    public const int ReasonInitializationFailure = 7;
    public const int ReasonPermissionChange = 8;
    public const int ReasonExcessiveResourceUsage = 9;
    public const int ReasonUserRequested = 10;
    public const int ReasonUserStopped = 11;
    public const int ReasonDependencyDied = 12;
    public const int ReasonOther = 13;
    public const int ReasonFreezer = 14;

    /// <summary>
    /// Inspect historical exit records (newest first) and return the most recent actionable crash
    /// newer than <paramref name="dismissedTimestampUtcMs"/>, or null if the last exit was normal.
    /// </summary>
    public static ProcessCrashSummary? ClassifyLatest(
        IReadOnlyList<ProcessExitRecord> records,
        long dismissedTimestampUtcMs = 0)
    {
        if (records.Count == 0)
            return null;

        // Only inspect the most recent exit so an older crash doesn't re-alert after a clean session.
        ProcessExitRecord latest = records[0];
        if (latest.TimestampUtcMs <= dismissedTimestampUtcMs)
            return null;

        return ClassifySingle(latest);
    }

    public static ProcessCrashSummary? ClassifySingle(ProcessExitRecord record)
    {
        long memKb = record.PssKb > 0 ? record.PssKb : record.RssKb;
        long memMb = memKb > 0 ? (long)Math.Round(memKb / 1024.0) : 0;
        string ramNote = memMb > 0 ? $" (RAM used: ~{memMb:N0} MB)" : string.Empty;

        return record.ReasonCode switch
        {
            ReasonLowMemory => new ProcessCrashSummary(
                Kind: CrashExitKind.LowMemoryOom,
                TimestampUtcMs: record.TimestampUtcMs,
                MemoryMb: memMb,
                Title: $"Closed by Android: Out of Memory{ramNote}",
                Explanation: "Android's Low Memory Killer terminated the game silently because RAM was full. This leaves no error in SMAPI-latest.txt.",
                SuggestedAction: "Disable heavy content/texture mods, close other apps, and set Launcher battery mode to Unrestricted.",
                RawDescription: record.Description),

            ReasonCrashNative => new ProcessCrashSummary(
                Kind: CrashExitKind.NativeCrash,
                TimestampUtcMs: record.TimestampUtcMs,
                MemoryMb: memMb,
                Title: $"Native Runtime Crash{ramNote}",
                Explanation: "The native Mono/Android runtime crashed before SMAPI could write an error log.",
                SuggestedAction: "Check for incompatible C#/Harmony mods, clear .smapi/rewrite-cache, or disable recently added mods.",
                RawDescription: record.Description),

            ReasonAnr => new ProcessCrashSummary(
                Kind: CrashExitKind.AnrFreeze,
                TimestampUtcMs: record.TimestampUtcMs,
                MemoryMb: memMb,
                Title: "Closed by Android: App Not Responding (ANR)",
                Explanation: "The app froze long enough for Android to force-close it.",
                SuggestedAction: "Avoid touching the screen during heavy loading and set Launcher battery mode to Unrestricted.",
                RawDescription: record.Description),

            ReasonCrash => new ProcessCrashSummary(
                Kind: CrashExitKind.AppCrash,
                TimestampUtcMs: record.TimestampUtcMs,
                MemoryMb: memMb,
                Title: "Unhandled App Crash",
                Explanation: "The launcher or game process terminated with an unhandled exception.",
                SuggestedAction: "Review the error explanations below or share your log to smapi.io/log.",
                RawDescription: record.Description),

            ReasonExcessiveResourceUsage or ReasonFreezer => new ProcessCrashSummary(
                Kind: CrashExitKind.ExcessiveResourceKill,
                TimestampUtcMs: record.TimestampUtcMs,
                MemoryMb: memMb,
                Title: $"Killed by Android Battery / Resource Limiter{ramNote}",
                Explanation: "Android killed the background or heavy process due to battery/CPU/memory restrictions.",
                SuggestedAction: "Set SMAPI Launcher battery optimization to Unrestricted in Android Settings.",
                RawDescription: record.Description),

            // Normal exits (ExitSelf, UserRequested, UserStopped, PermissionChange, Signaled, Other, etc.)
            _ => null
        };
    }
}
