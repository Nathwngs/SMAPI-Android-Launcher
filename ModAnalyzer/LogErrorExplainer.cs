using System.Text.RegularExpressions;

namespace ModAnalyzer;

public enum LogDiagnosisCategory
{
    VersionMismatch,
    StoragePermission,
    OutOfMemory,
    MissingFileOrAsset,
    InvalidJson,
    SkippedOrMissingDependency,
    HarmonyOrMobileIncompat,
    StorageIoOrDiskFull,
    ModRuntimeError
}

public sealed record LogDiagnosis(
    LogDiagnosisCategory Category,
    string Title,
    string Summary,
    string SuggestedAction,
    string? CulpritMod,
    string SampleLine,
    int Occurrences);

/// <summary>
/// Translates SMAPI log errors and .NET stack traces into plain-language diagnoses,
/// grouping repeated occurrences by (Category, CulpritMod).
/// </summary>
public static class LogErrorExplainer
{
    private const int MaxDiagnoses = 20;

    // Matches "[09:25:12 ERROR Mod Name] message" or "[09:25:12 ALERT SMAPI] message"
    private static readonly Regex HeaderRegex = new(
        @"^\[(?:\d{2}:\d{2}:\d{2})\s+(?<level>ERROR|ALERT|WARN|INFO|DEBUG|TRACE)\s+(?<source>[^\]]+)\]\s*(?<msg>.*)$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    // Matches "The <Mod> mod failed on ..." or "- <Mod> 1.2.3 because ..."
    private static readonly Regex ModFailedRegex = new(
        @"(?:The\s+(?<mod>.+?)\s+mod\s+failed|^\s*-\s+(?<mod2>.+?)\s+\d+\.\d+[^\s]*\s+because\b)",
        RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly HashSet<string> GenericSources = new(StringComparer.OrdinalIgnoreCase)
    {
        "SMAPI",
        "game",
        "Console",
        "Android"
    };

    private sealed class MutableGroup
    {
        public LogDiagnosisCategory Category { get; }
        public string Title { get; }
        public string Summary { get; }
        public string SuggestedAction { get; }
        public string? CulpritMod { get; }
        public string SampleLine { get; }
        public int Occurrences { get; set; }

        public MutableGroup(
            LogDiagnosisCategory category,
            string title,
            string summary,
            string suggestedAction,
            string? culpritMod,
            string sampleLine)
        {
            Category = category;
            Title = title;
            Summary = summary;
            SuggestedAction = suggestedAction;
            CulpritMod = culpritMod;
            SampleLine = sampleLine;
            Occurrences = 1;
        }
    }

    public static List<LogDiagnosis> Analyze(IReadOnlyList<string> lines)
    {
        if (lines.Count == 0)
            return new List<LogDiagnosis>();

        var groups = new Dictionary<string, MutableGroup>(StringComparer.OrdinalIgnoreCase);

        string? activeLevel = null;
        string? activeSource = null;

        for (int i = 0; i < lines.Count; i++)
        {
            string line = lines[i];
            if (string.IsNullOrWhiteSpace(line))
                continue;

            Match header = HeaderRegex.Match(line);
            string body;
            if (header.Success)
            {
                activeLevel = header.Groups["level"].Value;
                activeSource = header.Groups["source"].Value.Trim();
                body = header.Groups["msg"].Value;
            }
            else
            {
                // Continuation line (stack trace / indented detail)
                body = line.Trim();
            }

            bool isErrorBlock = string.Equals(activeLevel, "ERROR", StringComparison.OrdinalIgnoreCase)
                || string.Equals(activeLevel, "ALERT", StringComparison.OrdinalIgnoreCase);
            if (!isErrorBlock)
                continue;

            var match = Classify(body);
            if (match is null)
                continue;

            string? culprit = ResolveCulpritMod(activeSource, body);
            string key = $"{match.Value.Category}|{culprit ?? string.Empty}";
            if (groups.TryGetValue(key, out MutableGroup? existing))
            {
                existing.Occurrences++;
                continue;
            }

            if (groups.Count >= MaxDiagnoses)
                continue;

            string sample = body.Length > 180 ? body[..177] + "..." : body;
            groups[key] = new MutableGroup(
                match.Value.Category,
                match.Value.Title,
                match.Value.Summary,
                match.Value.Action,
                culprit,
                sample);
        }

        return groups.Values
            .OrderBy(g => g.Category)
            .ThenByDescending(g => g.Occurrences)
            .Select(g => new LogDiagnosis(
                g.Category,
                g.Title,
                g.Summary,
                g.SuggestedAction,
                g.CulpritMod,
                g.SampleLine,
                g.Occurrences))
            .ToList();
    }

    private static string? ResolveCulpritMod(string? source, string body)
    {
        if (!string.IsNullOrWhiteSpace(source) && !GenericSources.Contains(source))
            return source;

        Match m = ModFailedRegex.Match(body);
        if (m.Success)
        {
            string mod = m.Groups["mod"].Success ? m.Groups["mod"].Value : m.Groups["mod2"].Value;
            mod = mod.Trim();
            if (mod.Length > 0 && !GenericSources.Contains(mod))
                return mod;
        }

        return null;
    }

    private static (LogDiagnosisCategory Category, string Title, string Summary, string Action)? Classify(string text)
    {
        // Order matters: check specific exceptions before generic ones.
        if (ContainsAny(text,
            "OutOfMemoryException",
            "OutOfMemoryError",
            "Insufficient memory"))
        {
            return (
                LogDiagnosisCategory.OutOfMemory,
                "Out of Memory (RAM Full)",
                "The device ran out of RAM while loading textures or large mods.",
                "Disable heavy expansion or HD texture mods and close background apps.");
        }

        if (ContainsAny(text,
            "UnauthorizedAccessException",
            "Permission denied",
            "EACCES",
            "Access to the path"))
        {
            return (
                LogDiagnosisCategory.StoragePermission,
                "Android Storage Permission Blocked",
                "Android blocked reading or writing a file or folder.",
                "Install mods using Launcher's + Add button instead of manually copying into Android/data.");
        }

        if (ContainsAny(text,
            "MissingMethodException",
            "MissingFieldException",
            "TypeLoadException",
            "Broken code in",
            "Method not found:",
            "Field not found:",
            "no longer compatible"))
        {
            return (
                LogDiagnosisCategory.VersionMismatch,
                "Mod / Game Version Mismatch",
                "This mod targets a different Stardew Valley or SMAPI version, or needs an Android-compatible port.",
                "Update the mod or SMAPI to match your game version, or disable this mod.");
        }

        if (ContainsAny(text,
            "HarmonyException",
            "HarmonyLib",
            "Detour",
            "InvalidProgramException",
            "ILGenerator"))
        {
            return (
                LogDiagnosisCategory.HarmonyOrMobileIncompat,
                "Harmony Patch / Mobile Incompatibility",
                "A C# mod failed to patch game code on Android ARM64 or conflicted with another C# mod.",
                "Check if an Android-compatible version exists, or disable this mod.");
        }

        if (ContainsAny(text,
            "JsonReaderException",
            "JsonSerializationException",
            "invalid JSON",
            "invalid manifest.json",
            "couldn't parse"))
        {
            return (
                LogDiagnosisCategory.InvalidJson,
                "Broken JSON File",
                "A manifest.json, content.json, or config.json file contains invalid JSON syntax.",
                "Fix the file in the Mod JSON Editor or reinstall the mod from its original archive.");
        }

        if (ContainsAny(text,
            "requires mods which aren't installed",
            "required mod",
            "which isn't installed",
            "needs a newer version of"))
        {
            return (
                LogDiagnosisCategory.SkippedOrMissingDependency,
                "Missing or Outdated Dependency",
                "SMAPI skipped a mod because a required dependency is missing, disabled, or outdated.",
                "Open the Mods tab health banner to enable or install the required mod.");
        }

        if (ContainsAny(text,
            "No space left on device",
            "ENOSPC",
            "Disk full",
            "System.IO.IOException"))
        {
            return (
                LogDiagnosisCategory.StorageIoOrDiskFull,
                "Storage I/O or Disk Full",
                "The device could not read or write a file (storage may be full or a file is locked).",
                "Free up device storage space and restart the launcher.");
        }

        if (ContainsAny(text,
            "FileNotFoundException",
            "DirectoryNotFoundException",
            "Could not load file or assembly",
            "ContentLoadException",
            "AssetLoadException"))
        {
            return (
                LogDiagnosisCategory.MissingFileOrAsset,
                "Missing File, DLL, or Asset",
                "A mod tried to load a file or asset that is missing (often incomplete extraction or nested folders).",
                "Delete the mod and reinstall it from its original .zip or .rar file.");
        }

        if (ContainsAny(text,
            "NullReferenceException",
            "KeyNotFoundException",
            "IndexOutOfRangeException",
            "ArgumentOutOfRangeException",
            "InvalidCastException",
            "FormatException"))
        {
            return (
                LogDiagnosisCategory.ModRuntimeError,
                "Mod Runtime Error",
                "A mod threw an unexpected error while running in-game.",
                "Update the mod, reset its config.json, or disable it if crashes persist.");
        }

        return null;
    }

    private static bool ContainsAny(string text, params string[] patterns)
    {
        foreach (string pattern in patterns)
        {
            if (text.Contains(pattern, StringComparison.OrdinalIgnoreCase))
                return true;
        }
        return false;
    }
}
