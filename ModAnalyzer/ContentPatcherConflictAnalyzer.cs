using System.Text.Json;

namespace ModAnalyzer;

/// <summary>
/// Scans enabled Content Patcher packs' content.json (and Included JSON files) to detect
/// asset-level conflicts before launching the game.
/// </summary>
public static class ContentPatcherConflictAnalyzer
{
    private const int MaxIncludeDepth = 8;
    private const int MaxFilesPerMod = 200;
    private static readonly string[] Seasons = ["spring", "summer", "fall", "winter"];

    private readonly record struct Rect(int X, int Y, int Width, int Height)
    {
        public bool Intersects(Rect other) =>
            X < other.X + other.Width
            && X + Width > other.X
            && Y < other.Y + other.Height
            && Y + Height > other.Y;
    }

    private sealed record PatchEntry(
        ModDescriptor Mod,
        string Action,
        string NormalizedTarget,
        string DisplayTarget,
        string RawTarget,
        bool IsConditional,
        bool HasDynamicToken,
        bool IsReplaceMode,
        Rect? ToArea,
        HashSet<string>? DataKeys);

    public static List<ModIssue> Analyze(IReadOnlyList<ModDescriptor> mods)
    {
        var patches = new List<PatchEntry>();

        foreach (ModDescriptor mod in mods)
        {
            if (!mod.Enabled || !mod.IsContentPatcherPack || mod.ParseError is not null)
                continue;

            string contentPath = Path.Combine(mod.FolderPath, "content.json");
            if (!File.Exists(contentPath))
                continue;

            var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            int fileCount = 0;
            ScanContentFile(mod, contentPath, depth: 0, visited, ref fileCount, inheritedConditional: false, patches);
        }

        return DetectConflicts(patches);
    }

    private static void ScanContentFile(
        ModDescriptor mod,
        string filePath,
        int depth,
        HashSet<string> visited,
        ref int fileCount,
        bool inheritedConditional,
        List<PatchEntry> patches)
    {
        if (depth > MaxIncludeDepth || fileCount >= MaxFilesPerMod)
            return;

        string fullPath;
        try
        {
            fullPath = Path.GetFullPath(filePath);
        }
        catch
        {
            return;
        }

        if (!IsWithinDirectory(mod.FolderPath, fullPath) || !visited.Add(fullPath) || !File.Exists(fullPath))
            return;

        fileCount++;

        JsonDocument doc;
        try
        {
            using FileStream stream = File.OpenRead(fullPath);
            doc = JsonDocument.Parse(stream, ManifestScanner.RelaxedJsonOptions);
        }
        catch
        {
            // Malformed content.json is ignored here (CP itself will report exact JSON syntax error)
            return;
        }

        using (doc)
        {
            if (doc.RootElement.ValueKind != JsonValueKind.Object)
                return;

            if (!ManifestScanner.TryGetProperty(doc.RootElement, "Changes", out JsonElement changesEl)
                || changesEl.ValueKind != JsonValueKind.Array)
                return;

            foreach (JsonElement change in changesEl.EnumerateArray())
            {
                if (change.ValueKind != JsonValueKind.Object)
                    continue;

                string? action = ManifestScanner.GetString(change, "Action")?.Trim();
                if (string.IsNullOrWhiteSpace(action))
                    continue;

                bool hasWhen = ManifestScanner.TryGetProperty(change, "When", out JsonElement whenEl)
                    && whenEl.ValueKind == JsonValueKind.Object
                    && whenEl.EnumerateObject().MoveNext();
                bool isConditional = inheritedConditional || hasWhen;

                if (string.Equals(action, "Include", StringComparison.OrdinalIgnoreCase))
                {
                    string? fromFile = ManifestScanner.GetString(change, "FromFile");
                    if (string.IsNullOrWhiteSpace(fromFile))
                        continue;

                    foreach (string rawRel in fromFile.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                    {
                        if (rawRel.Contains("{{", StringComparison.Ordinal))
                            continue;

                        string includedPath = Path.Combine(mod.FolderPath, rawRel.Replace('/', Path.DirectorySeparatorChar));
                        ScanContentFile(mod, includedPath, depth + 1, visited, ref fileCount, isConditional, patches);
                    }
                    continue;
                }

                string? rawTarget = ManifestScanner.GetString(change, "Target");
                if (string.IsNullOrWhiteSpace(rawTarget))
                    continue;

                string normalizedAction = NormalizeAction(action);
                if (normalizedAction.Length == 0)
                    continue;

                string? patchMode = ManifestScanner.GetString(change, "PatchMode")?.Trim();
                bool isReplaceMode = string.Equals(patchMode, "Replace", StringComparison.OrdinalIgnoreCase);

                Rect? toArea = normalizedAction is "EditImage" or "EditMap"
                    ? ParseArea(change, "ToArea")
                    : null;

                HashSet<string>? dataKeys = normalizedAction == "EditData"
                    ? ExtractDataKeys(change)
                    : null;

                foreach (string singleTarget in rawTarget.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                {
                    foreach ((string expanded, bool hasOtherToken) in ExpandTargets(singleTarget))
                    {
                        string norm = NormalizeAssetName(expanded);
                        if (norm.Length == 0)
                            continue;

                        patches.Add(new PatchEntry(
                            Mod: mod,
                            Action: normalizedAction,
                            NormalizedTarget: norm,
                            DisplayTarget: expanded.Replace('\\', '/').Trim('/'),
                            RawTarget: singleTarget.Replace('\\', '/').Trim('/'),
                            IsConditional: isConditional,
                            HasDynamicToken: hasOtherToken,
                            IsReplaceMode: isReplaceMode,
                            ToArea: toArea,
                            DataKeys: dataKeys));
                    }
                }
            }
        }
    }

    private static List<ModIssue> DetectConflicts(List<PatchEntry> patches)
    {
        var issues = new List<ModIssue>();
        var emittedPairs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (IGrouping<string, PatchEntry> group in patches.GroupBy(p => p.NormalizedTarget, StringComparer.OrdinalIgnoreCase))
        {
            List<PatchEntry> entries = group.ToList();
            if (entries.Select(e => e.Mod.FolderPath).Distinct(StringComparer.OrdinalIgnoreCase).Count() < 2)
                continue;

            // 1. Load vs Load between distinct mods
            List<PatchEntry> loads = entries.Where(e => e.Action == "Load").ToList();
            for (int i = 0; i < loads.Count; i++)
            {
                for (int j = i + 1; j < loads.Count; j++)
                {
                    PatchEntry a = loads[i];
                    PatchEntry b = loads[j];
                    if (SameMod(a, b))
                        continue;

                    string displayTarget = string.Equals(a.RawTarget, b.RawTarget, StringComparison.OrdinalIgnoreCase)
                        ? a.RawTarget
                        : a.DisplayTarget;
                    string pairKey = MakePairKey("LOAD", a.Mod.FolderPath, b.Mod.FolderPath, displayTarget.ToLowerInvariant());
                    if (!emittedPairs.Add(pairKey))
                        continue;

                    bool conditional = a.IsConditional || b.IsConditional || a.HasDynamicToken || b.HasDynamicToken;
                    IssueSeverity severity = conditional ? IssueSeverity.Warning : IssueSeverity.Error;
                    string condNote = conditional ? " (conditional/tokenized)" : string.Empty;

                    issues.Add(new ModIssue(
                        Severity: severity,
                        Kind: IssueKind.HardAssetConflict,
                        ModFolderPath: a.Mod.FolderPath,
                        ModUniqueId: a.Mod.UniqueId,
                        ModName: a.Mod.Name,
                        Message: $"Conflicts with '{b.Mod.Name}': both Load '{displayTarget}'{condNote}.",
                        SuggestedFix: SuggestedFixKind.DisableRelatedMod,
                        RelatedModUniqueId: b.Mod.UniqueId,
                        RelatedModName: b.Mod.Name,
                        RelatedModFolderPath: b.Mod.FolderPath,
                        TargetAsset: displayTarget));
                }
            }

            // 2. EditImage / EditMap overlap between distinct mods
            List<PatchEntry> visualEdits = entries
                .Where(e => e.Action is "EditImage" or "EditMap")
                .ToList();
            for (int i = 0; i < visualEdits.Count; i++)
            {
                for (int j = i + 1; j < visualEdits.Count; j++)
                {
                    PatchEntry a = visualEdits[i];
                    PatchEntry b = visualEdits[j];
                    if (SameMod(a, b) || a.Action != b.Action)
                        continue;

                    // Non-overlapping explicit ToArea rectangles do not conflict.
                    if (a.ToArea is not null && b.ToArea is not null && !a.ToArea.Value.Intersects(b.ToArea.Value))
                        continue;

                    string displayTarget = string.Equals(a.RawTarget, b.RawTarget, StringComparison.OrdinalIgnoreCase)
                        ? a.RawTarget
                        : a.DisplayTarget;
                    string pairKey = MakePairKey(a.Action, a.Mod.FolderPath, b.Mod.FolderPath, displayTarget.ToLowerInvariant());
                    if (!emittedPairs.Add(pairKey))
                        continue;

                    string condNote = (a.IsConditional || b.IsConditional || a.HasDynamicToken || b.HasDynamicToken)
                        ? " (conditional)"
                        : string.Empty;

                    issues.Add(new ModIssue(
                        Severity: IssueSeverity.Warning,
                        Kind: IssueKind.AssetOverlapConflict,
                        ModFolderPath: a.Mod.FolderPath,
                        ModUniqueId: a.Mod.UniqueId,
                        ModName: a.Mod.Name,
                        Message: $"Overlaps with '{b.Mod.Name}': both {a.Action} '{displayTarget}'{condNote}.",
                        SuggestedFix: SuggestedFixKind.DisableRelatedMod,
                        RelatedModUniqueId: b.Mod.UniqueId,
                        RelatedModName: b.Mod.Name,
                        RelatedModFolderPath: b.Mod.FolderPath,
                        TargetAsset: displayTarget));
                }
            }

            // 3. EditData key-level overlap between distinct mods (avoids false positives on Data/Objects etc.)
            List<PatchEntry> dataEdits = entries
                .Where(e => e.Action == "EditData" && e.DataKeys is not null && e.DataKeys.Count > 0)
                .ToList();
            for (int i = 0; i < dataEdits.Count; i++)
            {
                for (int j = i + 1; j < dataEdits.Count; j++)
                {
                    PatchEntry a = dataEdits[i];
                    PatchEntry b = dataEdits[j];
                    if (SameMod(a, b))
                        continue;

                    List<string> sharedKeys = a.DataKeys!
                        .Where(k => b.DataKeys!.Contains(k))
                        .Take(3)
                        .ToList();
                    if (sharedKeys.Count == 0)
                        continue;

                    string displayTarget = string.Equals(a.RawTarget, b.RawTarget, StringComparison.OrdinalIgnoreCase)
                        ? a.RawTarget
                        : a.DisplayTarget;
                    string pairKey = MakePairKey("DATA", a.Mod.FolderPath, b.Mod.FolderPath, displayTarget.ToLowerInvariant());
                    if (!emittedPairs.Add(pairKey))
                        continue;

                    string keysSummary = string.Join(", ", sharedKeys);
                    issues.Add(new ModIssue(
                        Severity: IssueSeverity.Warning,
                        Kind: IssueKind.DataKeyConflict,
                        ModFolderPath: a.Mod.FolderPath,
                        ModUniqueId: a.Mod.UniqueId,
                        ModName: a.Mod.Name,
                        Message: $"Overlaps with '{b.Mod.Name}': both EditData '{displayTarget}' (keys: {keysSummary}).",
                        SuggestedFix: SuggestedFixKind.DisableRelatedMod,
                        RelatedModUniqueId: b.Mod.UniqueId,
                        RelatedModName: b.Mod.Name,
                        RelatedModFolderPath: b.Mod.FolderPath,
                        TargetAsset: $"{displayTarget} [{keysSummary}]"));
                }
            }
        }

        return issues;
    }

    private static bool SameMod(PatchEntry a, PatchEntry b)
    {
        if (string.Equals(a.Mod.FolderPath, b.Mod.FolderPath, StringComparison.OrdinalIgnoreCase))
            return true;
        if (a.Mod.UniqueId is not null && b.Mod.UniqueId is not null
            && string.Equals(a.Mod.UniqueId, b.Mod.UniqueId, StringComparison.OrdinalIgnoreCase))
            return true;
        return false;
    }

    private static string MakePairKey(string kind, string pathA, string pathB, string target)
    {
        bool aFirst = string.Compare(pathA, pathB, StringComparison.OrdinalIgnoreCase) <= 0;
        return aFirst
            ? $"{kind}|{pathA}|{pathB}|{target}"
            : $"{kind}|{pathB}|{pathA}|{target}";
    }

    private static string NormalizeAction(string action) => action.ToLowerInvariant() switch
    {
        "load" => "Load",
        "editimage" => "EditImage",
        "editmap" => "EditMap",
        "editdata" => "EditData",
        _ => string.Empty
    };

    private static string NormalizeAssetName(string target)
    {
        string normalized = target.Trim().Replace('\\', '/').Trim('/');
        if (normalized.EndsWith(".xnb", StringComparison.OrdinalIgnoreCase))
            normalized = normalized[..^4];
        return normalized.ToLowerInvariant();
    }

    private static IEnumerable<(string Expanded, bool HasOtherToken)> ExpandTargets(string target)
    {
        const string seasonToken = "{{Season}}";
        int idx = target.IndexOf(seasonToken, StringComparison.OrdinalIgnoreCase);
        if (idx >= 0)
        {
            foreach (string season in Seasons)
            {
                string replaced = string.Concat(target.AsSpan(0, idx), season, target.AsSpan(idx + seasonToken.Length));
                bool hasOther = replaced.Contains("{{", StringComparison.Ordinal);
                yield return (replaced, hasOther);
            }
            yield break;
        }

        yield return (target, target.Contains("{{", StringComparison.Ordinal));
    }

    private static Rect? ParseArea(JsonElement change, string propertyName)
    {
        if (!ManifestScanner.TryGetProperty(change, propertyName, out JsonElement areaEl)
            || areaEl.ValueKind != JsonValueKind.Object)
            return null;

        int? x = GetInt(areaEl, "X");
        int? y = GetInt(areaEl, "Y");
        int? w = GetInt(areaEl, "Width");
        int? h = GetInt(areaEl, "Height");
        if (x is null || y is null || w is null || h is null || w <= 0 || h <= 0)
            return null;

        return new Rect(x.Value, y.Value, w.Value, h.Value);
    }

    private static HashSet<string>? ExtractDataKeys(JsonElement change)
    {
        HashSet<string>? keys = null;

        if (ManifestScanner.TryGetProperty(change, "Entries", out JsonElement entriesEl)
            && entriesEl.ValueKind == JsonValueKind.Object)
        {
            keys ??= new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (JsonProperty prop in entriesEl.EnumerateObject())
                keys.Add(prop.Name);
        }

        if (ManifestScanner.TryGetProperty(change, "Fields", out JsonElement fieldsEl)
            && fieldsEl.ValueKind == JsonValueKind.Object)
        {
            keys ??= new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (JsonProperty prop in fieldsEl.EnumerateObject())
                keys.Add(prop.Name);
        }

        return keys;
    }

    private static int? GetInt(JsonElement obj, string name)
    {
        return ManifestScanner.TryGetProperty(obj, name, out JsonElement el)
            && el.ValueKind == JsonValueKind.Number
            && el.TryGetInt32(out int val)
            ? val
            : null;
    }

    private static bool IsWithinDirectory(string rootDir, string fullFilePath)
    {
        string root = Path.GetFullPath(rootDir).TrimEnd(Path.DirectorySeparatorChar)
            + Path.DirectorySeparatorChar;
        return fullFilePath.StartsWith(root, StringComparison.OrdinalIgnoreCase);
    }
}
