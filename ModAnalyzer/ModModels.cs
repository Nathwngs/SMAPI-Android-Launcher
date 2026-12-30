namespace ModAnalyzer;

public enum IssueSeverity
{
    Warning,
    Error
}

public enum IssueKind
{
    InvalidManifest,
    DuplicateUniqueId,
    MissingEntryDll,
    MissingDependency,
    DisabledDependency,
    OutdatedDependency,
    IncompatibleSmapiVersion,
    IncompatibleGameVersion,
    HardAssetConflict,
    AssetOverlapConflict,
    DataKeyConflict
}

public enum SuggestedFixKind
{
    None,
    EnableRelatedMod,
    DisableThisMod,
    DisableRelatedMod
}

public sealed record ModDependencyRef(
    string UniqueId,
    string? MinimumVersionText,
    ModVersion? MinimumVersion,
    bool IsRequired,
    bool IsContentPackFor = false);

public sealed record ModDescriptor(
    string FolderPath,
    string ManifestPath,
    string? UniqueId,
    string Name,
    string? VersionText,
    ModVersion? Version,
    string? MinimumApiVersionText,
    ModVersion? MinimumApiVersion,
    string? MinimumGameVersionText,
    ModVersion? MinimumGameVersion,
    string? EntryDll,
    ModDependencyRef? ContentPackFor,
    IReadOnlyList<ModDependencyRef> Dependencies,
    bool Enabled,
    string? ParseError = null,
    IReadOnlyList<string>? UpdateKeys = null)
{
    public bool IsContentPatcherPack =>
        ContentPackFor is not null
        && string.Equals(ContentPackFor.UniqueId, "Pathoschild.ContentPatcher", StringComparison.OrdinalIgnoreCase);
}

public sealed record ModIssue(
    IssueSeverity Severity,
    IssueKind Kind,
    string ModFolderPath,
    string? ModUniqueId,
    string ModName,
    string Message,
    SuggestedFixKind SuggestedFix = SuggestedFixKind.None,
    string? RelatedModUniqueId = null,
    string? RelatedModName = null,
    string? RelatedModFolderPath = null,
    string? TargetAsset = null);

public sealed record ModAnalysisReport(
    IReadOnlyList<ModDescriptor> Mods,
    IReadOnlyList<ModIssue> Issues)
{
    public int ErrorCount => Issues.Count(i => i.Severity == IssueSeverity.Error);
    public int WarningCount => Issues.Count(i => i.Severity == IssueSeverity.Warning);

    public IReadOnlyList<ModIssue> GetIssuesForMod(string modFolderPath)
    {
        return Issues
            .Where(i =>
                string.Equals(i.ModFolderPath, modFolderPath, StringComparison.OrdinalIgnoreCase)
                || string.Equals(i.RelatedModFolderPath, modFolderPath, StringComparison.OrdinalIgnoreCase))
            .ToList();
    }
}
