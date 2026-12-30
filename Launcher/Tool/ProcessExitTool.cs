using Android.App;
using Android.Content;
using Android.OS;
using ModAnalyzer;
using System;
using System.Collections.Generic;
using Xamarin.Essentials;

namespace Launcher.Tool;

/// <summary>
/// Reads Android 11+ (API 30+) historical process exit reasons to detect silent OOM/LMK,
/// native runtime crashes, and ANRs that leave no error in SMAPI-latest.txt.
/// </summary>
internal static class ProcessExitTool
{
    const string DismissedExitPrefKey = "last_dismissed_exit_ts";

    public static ProcessCrashSummary GetLatestCrash()
    {
        if (!OperatingSystem.IsAndroidVersionAtLeast(30))
            return null;

        try
        {
            var context = Application.Context;
            var am = context.GetSystemService(Context.ActivityService) as ActivityManager;
            if (am is null)
                return null;

            var reasons = am.GetHistoricalProcessExitReasons(context.PackageName, 0, 5);
            if (reasons is null || reasons.Count == 0)
                return null;

            var records = new List<ProcessExitRecord>(reasons.Count);
            foreach (var info in reasons)
            {
                records.Add(new ProcessExitRecord(
                    ReasonCode: (int)info.Reason,
                    TimestampUtcMs: info.Timestamp,
                    PssKb: info.Pss,
                    RssKb: info.Rss,
                    Description: info.Description));
            }

            long dismissedTs = Preferences.Get(DismissedExitPrefKey, 0L);
            return ProcessExitAnalyzer.ClassifyLatest(records, dismissedTs);
        }
        catch (Exception ex)
        {
            Console.WriteLine("ProcessExitTool.GetLatestCrash failed: " + ex);
            return null;
        }
    }

    public static void DismissCrash(long timestampUtcMs)
    {
        if (timestampUtcMs > 0)
            Preferences.Set(DismissedExitPrefKey, timestampUtcMs);
    }
}
