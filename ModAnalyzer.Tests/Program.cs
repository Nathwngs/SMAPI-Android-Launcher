using System.Text;
using ModAnalyzer;

int passed = 0;
int failed = 0;

void Run(string name, Action test)
{
    try
    {
        test();
        passed++;
        Console.WriteLine($"[PASS] {name}");
    }
    catch (Exception ex)
    {
        failed++;
        Console.WriteLine($"[FAIL] {name}: {ex.Message}");
    }
}

void Assert(bool condition, string message)
{
    if (!condition)
        throw new Exception(message);
}

string MakeTempDir()
{
    string dir = Path.Combine(Path.GetTempPath(), "smapi-modanalyzer-test-" + Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(dir);
    return dir;
}

void WriteFile(string root, string relPath, string content, bool withBom = false)
{
    string full = Path.Combine(root, relPath);
    Directory.CreateDirectory(Path.GetDirectoryName(full)!);
    Encoding enc = new UTF8Encoding(encoderShouldEmitUTF8Identifier: withBom);
    File.WriteAllText(full, content, enc);
}

// 1. SemVer + legacy object version comparison
Run("ModVersion parses SemVer, prerelease, 2-part, 4-part", () =>
{
    Assert(ModVersion.TryParse("1.6", out var v16) && v16.Major == 1 && v16.Minor == 6 && v16.Patch == 0, "1.6 parse");
    Assert(ModVersion.TryParse("1.6.15.3", out var v1615) && v1615.Patch == 15, "4-part parse");
    Assert(ModVersion.TryParse("2.0.0-beta.2", out var beta2), "beta.2 parse");
    Assert(ModVersion.TryParse("2.0.0-beta.10", out var beta10), "beta.10 parse");
    Assert(ModVersion.TryParse("2.0.0", out var rel), "2.0.0 parse");
    Assert(beta2 < beta10, "beta.2 < beta.10 numerically");
    Assert(beta10 < rel, "prerelease < release");
});

// 2. Relaxed JSON (BOM + comments + trailing commas + legacy object Version)
Run("ManifestScanner handles BOM, comments, trailing commas, legacy version", () =>
{
    string dir = MakeTempDir();
    try
    {
        WriteFile(dir, "TestMod/manifest.json", """
        {
            // comment inside manifest
            "Name": "Legacy Mod",
            "UniqueID": "Author.LegacyMod",
            "Version": { "MajorVersion": 2, "MinorVersion": 3, "PatchVersion": 1, },
            "Dependencies": [
                { "UniqueID": "Author.Optional", "IsRequired": false, },
            ],
        }
        """, withBom: true);

        var report = ModHealthAnalyzer.AnalyzeDirectory(dir);
        Assert(report.Mods.Count == 1, $"Expected 1 mod, got {report.Mods.Count}");
        Assert(report.Mods[0].Version?.ToString() == "2.3.1", $"Expected 2.3.1, got {report.Mods[0].Version}");
        Assert(report.Issues.Count == 0, $"Expected 0 issues for optional dep, got {report.Issues.Count}");
    }
    finally { Directory.Delete(dir, true); }
});

// 3. Missing, Disabled, Outdated dependencies + SMAPI/Game version + Duplicate + Missing EntryDll
Run("ModDependencyAnalyzer detects all manifest health issues", () =>
{
    string dir = MakeTempDir();
    try
    {
        // Content Patcher (old version)
        WriteFile(dir, "ContentPatcher/manifest.json", """
        { "Name": "Content Patcher", "UniqueID": "Pathoschild.ContentPatcher", "Version": "2.0.0", "EntryDll": "ContentPatcher.dll" }
        """);
        WriteFile(dir, "ContentPatcher/ContentPatcher.dll", "fake");

        // Disabled host mod (via dot prefix)
        WriteFile(dir, ".SpaceCore/manifest.json", """
        { "Name": "SpaceCore", "UniqueID": "spacechase0.SpaceCore", "Version": "1.25.0" }
        """);

        // Mod with missing dep, disabled dep, outdated CP, high SMAPI requirement, missing DLL
        WriteFile(dir, "BrokenMod/manifest.json", """
        {
            "Name": "Broken Mod",
            "UniqueID": "Author.Broken",
            "Version": "1.0.0",
            "MinimumApiVersion": "4.9.0",
            "MinimumGameVersion": "1.7.0",
            "EntryDll": "Missing.dll",
            "ContentPackFor": { "UniqueID": "Pathoschild.ContentPatcher", "MinimumVersion": "2.5.0" },
            "Dependencies": [
                { "UniqueID": "Author.DoesNotExist" },
                { "UniqueID": "spacechase0.SpaceCore", "IsRequired": true }
            ]
        }
        """);

        // Duplicate UniqueID mod
        WriteFile(dir, "Dup1/manifest.json", """{ "Name": "Dup A", "UniqueID": "Author.Dup", "Version": "1.0.0" }""");
        WriteFile(dir, "Dup2/manifest.json", """{ "Name": "Dup B", "UniqueID": "Author.Dup", "Version": "1.0.0" }""");

        // Invalid JSON manifest
        WriteFile(dir, "BadJson/manifest.json", "{ broken json");

        var report = ModHealthAnalyzer.AnalyzeDirectory(
            dir,
            installedSmapiVersion: new ModVersion(4, 5, 2),
            installedGameVersion: new ModVersion(1, 6, 15));

        Assert(report.Issues.Any(i => i.Kind == IssueKind.MissingDependency && i.RelatedModUniqueId == "Author.DoesNotExist"), "MissingDependency");
        Assert(report.Issues.Any(i => i.Kind == IssueKind.DisabledDependency && i.SuggestedFix == SuggestedFixKind.EnableRelatedMod), "DisabledDependency + EnableRelatedMod fix");
        Assert(report.Issues.Any(i => i.Kind == IssueKind.OutdatedDependency && i.RelatedModUniqueId == "Pathoschild.ContentPatcher"), "OutdatedDependency");
        Assert(report.Issues.Any(i => i.Kind == IssueKind.IncompatibleSmapiVersion), "IncompatibleSmapiVersion");
        Assert(report.Issues.Any(i => i.Kind == IssueKind.IncompatibleGameVersion), "IncompatibleGameVersion");
        Assert(report.Issues.Any(i => i.Kind == IssueKind.MissingEntryDll), "MissingEntryDll");
        Assert(report.Issues.Any(i => i.Kind == IssueKind.DuplicateUniqueId), "DuplicateUniqueId");
        Assert(report.Issues.Any(i => i.Kind == IssueKind.InvalidManifest), "InvalidManifest");
    }
    finally { Directory.Delete(dir, true); }
});

// 4. DisabledMods keys from settings.json suppress issues for disabled mods & flag enabled dependents
Run("DisabledKeys snapshot disables mod without dot folder", () =>
{
    string dir = MakeTempDir();
    try
    {
        WriteFile(dir, "LibMod/manifest.json", """{ "Name": "LibMod", "UniqueID": "Author.Lib", "Version": "1.0.0" }""");
        WriteFile(dir, "UserMod/manifest.json", """
        {
            "Name": "UserMod", "UniqueID": "Author.User", "Version": "1.0.0",
            "Dependencies": [{ "UniqueID": "Author.Lib" }]
        }
        """);

        var disabled = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "Author.Lib" };
        var report = ModHealthAnalyzer.AnalyzeDirectory(dir, disabledKeys: disabled);
        Assert(report.Issues.Count == 1, $"Expected 1 issue, got {report.Issues.Count}");
        Assert(report.Issues[0].Kind == IssueKind.DisabledDependency, "Expected DisabledDependency");
        Assert(report.Issues[0].SuggestedFix == SuggestedFixKind.EnableRelatedMod, "Expected EnableRelatedMod");
    }
    finally { Directory.Delete(dir, true); }
});

// 5. Content Patcher conflicts: Load vs Load, Season expansion, Include + cycle guard, ToArea non-overlap, EditData keys
Run("ContentPatcherConflictAnalyzer detects real conflicts without false positives", () =>
{
    string dir = MakeTempDir();
    try
    {
        WriteFile(dir, "CP/manifest.json", """{ "Name": "Content Patcher", "UniqueID": "Pathoschild.ContentPatcher", "Version": "2.9.0" }""");

        // Pack A: unconditional Load Portraits/Abigail, Load Maps/{{Season}}_town via Include, EditImage ToArea(0,0,16,16), EditData Data/Objects keys 100 & shared_key
        WriteFile(dir, "PackA/manifest.json", """
        { "Name": "Pack A", "UniqueID": "Author.PackA", "Version": "1.0.0", "ContentPackFor": { "UniqueID": "Pathoschild.ContentPatcher" } }
        """);
        WriteFile(dir, "PackA/content.json", """
        {
            "Format": "2.0.0",
            "Changes": [
                { "Action": "Load", "Target": "Portraits/Abigail, Portraits/Alex", "FromFile": "a.png" },
                { "Action": "Include", "FromFile": "sub.json" },
                { "Action": "EditImage", "Target": "TileSheets/crops", "FromFile": "c.png", "ToArea": { "X": 0, "Y": 0, "Width": 16, "Height": 16 } },
                { "Action": "EditData", "Target": "Data/Objects", "Entries": { "PackA_Item": "a", "SharedKey": "a" } },
                // Safe non-conflicting asset
                { "Action": "EditData", "Target": "Data/Locations", "Entries": { "PackA_Loc": "x" } }
            ]
        }
        """);
        WriteFile(dir, "PackA/sub.json", """
        {
            "Changes": [
                { "Action": "Include", "FromFile": "content.json, ../../escape.json" },
                { "Action": "Load", "Target": "Maps/{{Season}}_town", "FromFile": "town.tmx" }
            ]
        }
        """);

        // Pack B: unconditional Load Portraits/Abigail (Hard Error), Load Maps/spring_town (Season match Hard Error),
        // EditImage TileSheets/crops non-overlapping ToArea(32,0,16,16) (NO conflict),
        // EditData Data/Objects SharedKey (DataKeyConflict), EditData Data/Locations PackB_Loc (NO conflict!)
        WriteFile(dir, "PackB/manifest.json", """
        { "Name": "Pack B", "UniqueID": "Author.PackB", "Version": "1.0.0", "ContentPackFor": { "UniqueID": "Pathoschild.ContentPatcher" } }
        """);
        WriteFile(dir, "PackB/content.json", """
        {
            "Format": "2.0.0",
            "Changes": [
                { "Action": "Load", "Target": "Portraits\\Abigail.xnb", "FromFile": "b.png" },
                { "Action": "Load", "Target": "Maps/spring_town", "FromFile": "spring.tmx" },
                { "Action": "EditImage", "Target": "TileSheets/crops", "FromFile": "c2.png", "ToArea": { "X": 32, "Y": 0, "Width": 16, "Height": 16 } },
                { "Action": "EditData", "Target": "Data/Objects", "Entries": { "PackB_Item": "b", "SharedKey": "b" } },
                { "Action": "EditData", "Target": "Data/Locations", "Entries": { "PackB_Loc": "y" } }
            ]
        }
        """);

        // Pack C: conditional Load Portraits/Alex (Warning due to When)
        WriteFile(dir, "PackC/manifest.json", """
        { "Name": "Pack C", "UniqueID": "Author.PackC", "Version": "1.0.0", "ContentPackFor": { "UniqueID": "Pathoschild.ContentPatcher" } }
        """);
        WriteFile(dir, "PackC/content.json", """
        {
            "Format": "2.0.0",
            "Changes": [
                { "Action": "Load", "Target": "Portraits/Alex", "FromFile": "c.png", "When": { "Season": "winter" } }
            ]
        }
        """);

        var report = ModHealthAnalyzer.AnalyzeDirectory(dir);

        Assert(report.Issues.Any(i => i.Kind == IssueKind.HardAssetConflict && i.Severity == IssueSeverity.Error
            && i.TargetAsset == "Portraits/Abigail"), "Hard conflict on Portraits/Abigail (case/slash/.xnb normalized)");
        Assert(report.Issues.Any(i => i.Kind == IssueKind.HardAssetConflict && i.Severity == IssueSeverity.Error
            && i.TargetAsset == "Maps/spring_town"), "Season expansion conflict on Maps/spring_town via Include");
        Assert(report.Issues.Any(i => i.Kind == IssueKind.HardAssetConflict && i.Severity == IssueSeverity.Warning
            && i.TargetAsset == "Portraits/Alex"), "Conditional Load downgraded to Warning");
        Assert(report.Issues.Any(i => i.Kind == IssueKind.DataKeyConflict
            && i.TargetAsset != null && i.TargetAsset.Contains("SharedKey")), "Shared EditData key detected");
        Assert(!report.Issues.Any(i => i.TargetAsset != null && i.TargetAsset.Contains("TileSheets/crops")), "Non-overlapping ToArea should NOT conflict");
        Assert(!report.Issues.Any(i => i.TargetAsset != null && i.TargetAsset.Contains("Data/Locations")), "Disjoint EditData keys should NOT conflict");
    }
    finally { Directory.Delete(dir, true); }
});

// 6. Both mods using Maps/{{Season}}_town emit 1 clean issue (not 4 seasonal duplicates)
Run("ContentPatcherConflictAnalyzer deduplicates {{Season}} vs {{Season}} into 1 issue", () =>
{
    string dir = MakeTempDir();
    try
    {
        WriteFile(dir, "CP/manifest.json", """{ "Name": "Content Patcher", "UniqueID": "Pathoschild.ContentPatcher", "Version": "2.9.0" }""");
        WriteFile(dir, "RecolorA/manifest.json", """{ "Name": "Recolor A", "UniqueID": "Author.RecA", "Version": "1.0.0", "ContentPackFor": { "UniqueID": "Pathoschild.ContentPatcher" } }""");
        WriteFile(dir, "RecolorA/content.json", """{ "Changes": [{ "Action": "EditImage", "Target": "Maps/{{Season}}_outdoorsTileSheet", "FromFile": "a.png" }] }""");
        WriteFile(dir, "RecolorB/manifest.json", """{ "Name": "Recolor B", "UniqueID": "Author.RecB", "Version": "1.0.0", "ContentPackFor": { "UniqueID": "Pathoschild.ContentPatcher" } }""");
        WriteFile(dir, "RecolorB/content.json", """{ "Changes": [{ "Action": "EditImage", "Target": "Maps/{{Season}}_outdoorsTileSheet", "FromFile": "b.png" }] }""");

        var report = ModHealthAnalyzer.AnalyzeDirectory(dir);
        int overlapCount = report.Issues.Count(i => i.Kind == IssueKind.AssetOverlapConflict);
        Assert(overlapCount == 1, $"Expected 1 deduplicated seasonal issue, got {overlapCount}");
        Assert(report.Issues[0].TargetAsset == "Maps/{{Season}}_outdoorsTileSheet", $"Expected raw seasonal target, got {report.Issues[0].TargetAsset}");
    }
    finally { Directory.Delete(dir, true); }
});

// 7. LogErrorExplainer translates real SMAPI stack traces & groups duplicates
Run("LogErrorExplainer translates stack traces, attributes culprit mod, groups duplicates", () =>
{
    string[] logLines =
    [
        "[10:01:02 INFO SMAPI] Loaded 12 mods.",
        "[10:01:05 ERROR SMAPI] Skipped mods",
        "[10:01:05 ERROR SMAPI]    - OldMod 1.2 because it's no longer compatible. Please check for a new version.",
        "[10:01:05 ERROR SMAPI]    - SVE Pack 1.0 because it requires mods which aren't installed (spacechase0.SpaceCore).",
        "[10:01:10 ERROR FancyMod] This mod failed in the GameLoop.DayStarted event. Technical details:",
        "System.MissingMethodException: Method not found: void StardewValley.Game1.oldMethod()",
        "   at FancyMod.ModEntry.OnDayStarted()",
        "[10:01:11 ERROR FancyMod] System.MissingMethodException: Method not found: void StardewValley.Game1.oldMethod()",
        "[10:01:15 ERROR StorageMod] System.UnauthorizedAccessException: Access to the path '/storage/emulated/0/Android/data/...' is denied.",
        "[10:01:20 ERROR TextureMod] System.OutOfMemoryException: Insufficient memory to continue.",
        "[10:01:25 ERROR BrokenJsonMod] Failed loading manifest: invalid JSON near line 4.",
        "[10:01:30 INFO SomeMod] Everything mentions NullReferenceException in INFO line should be ignored",
    ];

    var diagnoses = LogErrorExplainer.Analyze(logLines);

    Assert(diagnoses.Any(d => d.Category == LogDiagnosisCategory.VersionMismatch && d.CulpritMod == "FancyMod" && d.Occurrences == 2),
        "FancyMod MissingMethodException grouped with Occurrences == 2");
    Assert(diagnoses.Any(d => d.Category == LogDiagnosisCategory.VersionMismatch && d.CulpritMod == "OldMod"),
        "Extracted OldMod culprit from SMAPI skipped line");
    Assert(diagnoses.Any(d => d.Category == LogDiagnosisCategory.SkippedOrMissingDependency && d.CulpritMod == "SVE Pack"),
        "Extracted SVE Pack missing dependency");
    Assert(diagnoses.Any(d => d.Category == LogDiagnosisCategory.StoragePermission && d.CulpritMod == "StorageMod"),
        "UnauthorizedAccessException classified as StoragePermission");
    Assert(diagnoses.Any(d => d.Category == LogDiagnosisCategory.OutOfMemory && d.CulpritMod == "TextureMod"),
        "OutOfMemoryException classified as OutOfMemory");
    Assert(diagnoses.Any(d => d.Category == LogDiagnosisCategory.InvalidJson && d.CulpritMod == "BrokenJsonMod"),
        "InvalidJson classified");
    Assert(!diagnoses.Any(d => d.Category == LogDiagnosisCategory.ModRuntimeError),
        "INFO lines must not be classified as errors");
});

// 8. ProcessExitAnalyzer catches silent OOM/Native/ANR kills & ignores normal/dismissed exits
Run("ProcessExitAnalyzer classifies OOM/Native/ANR and ignores normal or dismissed exits", () =>
{
    var oom = ProcessExitAnalyzer.ClassifyLatest(
    [
        new ProcessExitRecord(ProcessExitAnalyzer.ReasonLowMemory, 1_700_000_000_000, PssKb: 1_900_000, RssKb: 0, Description: "low memory")
    ]);
    Assert(oom is not null && oom.Kind == CrashExitKind.LowMemoryOom && oom.MemoryMb == 1855,
        $"Expected OOM ~1855 MB, got {oom?.Kind} {oom?.MemoryMb}");

    var dismissed = ProcessExitAnalyzer.ClassifyLatest(
    [
        new ProcessExitRecord(ProcessExitAnalyzer.ReasonLowMemory, 1_700_000_000_000, PssKb: 1_000_000, RssKb: 0, Description: null)
    ], dismissedTimestampUtcMs: 1_700_000_000_000);
    Assert(dismissed is null, "Dismissed crash timestamp must return null");

    var normalSwipe = ProcessExitAnalyzer.ClassifyLatest(
    [
        new ProcessExitRecord(ProcessExitAnalyzer.ReasonUserRequested, 1_700_000_005_000, PssKb: 500_000, RssKb: 0, Description: "remove task"),
        new ProcessExitRecord(ProcessExitAnalyzer.ReasonLowMemory, 1_700_000_000_000, PssKb: 1_900_000, RssKb: 0, Description: "old oom")
    ]);
    Assert(normalSwipe is null, "Clean latest exit must not resurface older crash");

    var nativeCrash = ProcessExitAnalyzer.ClassifyLatest(
    [
        new ProcessExitRecord(ProcessExitAnalyzer.ReasonCrashNative, 1_700_000_010_000, PssKb: 0, RssKb: 1_024_000, Description: "SIGSEGV")
    ]);
    Assert(nativeCrash is not null && nativeCrash.Kind == CrashExitKind.NativeCrash && nativeCrash.MemoryMb == 1000,
        "Native crash should fall back to RssKb when PssKb is 0");
});

// 9. DocumentPathMapper maps document IDs safely and blocks path traversal
Run("DocumentPathMapper maps IDs safely and blocks path traversal attacks", () =>
{
    string dir = MakeTempDir();
    try
    {
        string modFile = Path.Combine(dir, "Mods", "SVE", "manifest.json");
        WriteFile(dir, "Mods/SVE/manifest.json", "{}");

        Assert(DocumentPathMapper.TryResolvePath(dir, DocumentPathMapper.RootDocumentId, out var rootResolved)
            && string.Equals(rootResolved, Path.GetFullPath(dir), StringComparison.OrdinalIgnoreCase), "Root resolves");
        Assert(DocumentPathMapper.TryBuildDocumentId(dir, modFile, out var docId)
            && docId == "smapi_root/Mods/SVE/manifest.json", $"Build docId failed: {docId}");
        Assert(DocumentPathMapper.TryResolvePath(dir, docId, out var roundTrip)
            && string.Equals(roundTrip, Path.GetFullPath(modFile), StringComparison.OrdinalIgnoreCase), "Round-trip resolve");

        // Security: traversal & invalid names must be rejected
        Assert(!DocumentPathMapper.TryResolvePath(dir, "smapi_root/../etc/passwd", out _), "Block .. traversal");
        Assert(!DocumentPathMapper.TryResolvePath(dir, "smapi_root/Mods\\..\\secret", out _), "Block backslash traversal");
        Assert(!DocumentPathMapper.TryResolvePath(dir, "other_root/Mods", out _), "Block foreign prefix");
        Assert(!DocumentPathMapper.TryResolvePath(dir, "smapi_root/Mods\0bad", out _), "Block null byte");
        Assert(!DocumentPathMapper.TryBuildDocumentId(dir, Path.GetDirectoryName(dir)!, out _), "Block parent outside root");
        Assert(!DocumentPathMapper.IsValidSingleName("../evil"), "Block traversal displayName");
        Assert(!DocumentPathMapper.IsValidSingleName("a/b"), "Block slash in displayName");
        Assert(DocumentPathMapper.IsValidSingleName("My Mod.zip"), "Allow valid displayName");

        // Child check & unique path deduplication
        Assert(DocumentPathMapper.IsChildDocument(dir, "smapi_root/Mods", docId), "IsChildDocument true for nested file");
        Assert(!DocumentPathMapper.IsChildDocument(dir, "smapi_root/Saves", docId), "IsChildDocument false for sibling tree");

        var docPath = DocumentPathMapper.BuildDocumentPath(dir, null, docId);
        Assert(docPath is not null
            && docPath.Count == 4
            && docPath[0] == "smapi_root"
            && docPath[1] == "smapi_root/Mods"
            && docPath[2] == "smapi_root/Mods/SVE"
            && docPath[3] == "smapi_root/Mods/SVE/manifest.json",
            "BuildDocumentPath produces full breadcrumb trail");
        Assert(DocumentPathMapper.BuildDocumentPath(dir, "smapi_root/Saves", docId) is null,
            "BuildDocumentPath rejects unrelated parent");

        string unique = DocumentPathMapper.PickUniquePath(Path.Combine(dir, "Mods", "SVE"), "manifest.json", isDirectory: false);
        Assert(Path.GetFileName(unique) == "manifest (1).json", $"Expected manifest (1).json, got {Path.GetFileName(unique)}");
    }
    finally { Directory.Delete(dir, true); }
});

// 10. ModUpdateChecker parses smapi.io v3 response (updates + Broken/Unofficial compatibility)
Run("ModUpdateChecker parses suggestedUpdate and compatibility statuses", () =>
{
    var mods = new List<ModDescriptor>
    {
        new("Mods/CP", "Mods/CP/manifest.json", "Pathoschild.ContentPatcher", "Content Patcher",
            "2.0.0", new ModVersion(2, 0, 0), null, null, null, null, "CP.dll", null, [], true, null, ["Nexus:1915"]),
        new("Mods/PyTK", "Mods/PyTK/manifest.json", "Platonymous.Toolkit", "PyTK",
            "1.22.0", new ModVersion(1, 22, 0), null, null, null, null, "PyTK.dll", null, [], true, null, ["Nexus:1726"]),
        new("Mods/UpToDate", "Mods/UpToDate/manifest.json", "Author.UpToDate", "UpToDate",
            "3.0.0", new ModVersion(3, 0, 0), null, null, null, null, null, null, [], true, null, ["Nexus:9999"]),
        new("Mods/LocalOnly", "Mods/LocalOnly/manifest.json", "Local.TestMod", "Local Test",
            "1.0.0", new ModVersion(1, 0, 0), null, null, null, null, null, null, [], true, null, []),
    };

    string requestJson = ModUpdateChecker.BuildRequestJson(mods, new ModVersion(4, 5, 2), new ModVersion(1, 6, 15));
    Assert(requestJson.Contains("\"platform\":\"Android\""), "Request sets Android platform");
    Assert(requestJson.Contains("\"Nexus:1915\""), "Request includes UpdateKeys");

    string fakeResponse = """
    [
      {
        "id": "Pathoschild.ContentPatcher",
        "suggestedUpdate": { "version": "2.9.1", "url": "https://www.nexusmods.com/stardewvalley/mods/1915" },
        "metadata": { "compatibilityStatus": "Ok" }
      },
      {
        "id": "Platonymous.Toolkit",
        "suggestedUpdate": null,
        "metadata": {
          "compatibilityStatus": "Broken",
          "compatibilitySummary": "No longer works in Stardew Valley 1.6.",
          "brokeIn": "1.6.0",
          "main": { "version": "1.24.0", "url": "https://www.nexusmods.com/stardewvalley/mods/1726" }
        }
      },
      {
        "id": "Author.UpToDate",
        "suggestedUpdate": null,
        "metadata": { "compatibilityStatus": "Ok" }
      },
      {
        "id": "Local.TestMod",
        "suggestedUpdate": null,
        "metadata": null
      }
    ]
    """;

    var (parsed, matchedCount) = ModUpdateChecker.ParseResponseJsonWithStats(fakeResponse, mods);
    Assert(parsed.Count == 2, $"Expected 2 actionable items, got {parsed.Count}");
    Assert(matchedCount == 3, $"Expected 3 matched mods (excluding Local.TestMod), got {matchedCount}");
    var cp = parsed.Single(p => p.UniqueId == "Pathoschild.ContentPatcher");
    Assert(cp.HasUpdate && cp.LatestVersion == "2.9.1" && cp.DownloadUrl!.Contains("1915"), "CP update parsed");
    var pytk = parsed.Single(p => p.UniqueId == "Platonymous.Toolkit");
    Assert(pytk.CompatibilityLevel == ModCompatibilityLevel.Incompatible && pytk.BrokeIn == "1.6.0", "PyTK Broken parsed");
});

// 11. Live smapi.io/api/v3.0/mods protocol check (outdated Content Patcher 2.0.0)
Run("ModUpdateChecker live smapi.io v3 API returns update for outdated Content Patcher", () =>
{
    var mods = new List<ModDescriptor>
    {
        new("Mods/CP", "Mods/CP/manifest.json", "Pathoschild.ContentPatcher", "Content Patcher",
            "2.0.0", new ModVersion(2, 0, 0), null, null, null, null, "CP.dll", null, [], true, null, ["Nexus:1915"]),
    };

    var report = ModUpdateChecker.CheckUpdatesAsync(mods, new ModVersion(4, 5, 2), new ModVersion(1, 6, 15)).GetAwaiter().GetResult();
    Assert(report.ErrorMessage is null, $"Live API error: {report.ErrorMessage}");
    Assert(report.UpdateCount == 1, $"Expected 1 update for CP 2.0.0, got {report.UpdateCount}");
    Console.WriteLine($"       -> smapi.io returned: Content Patcher {report.Items[0].InstalledVersion} -> {report.Items[0].LatestVersion} ({report.Items[0].DownloadUrl})");
});

Console.WriteLine($"Summary: {passed} passed, {failed} failed.");
return failed == 0 ? 0 : 1;
