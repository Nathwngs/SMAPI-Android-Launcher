namespace ModAnalyzer;

/// <summary>
/// Analyzes parsed mod manifests for missing/disabled/outdated dependencies, duplicate UniqueIDs,
/// missing entry DLLs, and SMAPI/game minimum version requirements.
/// </summary>
public static class ModDependencyAnalyzer
{
    public static List<ModIssue> Analyze(
        IReadOnlyList<ModDescriptor> mods,
        ModVersion? installedSmapiVersion = null,
        ModVersion? installedGameVersion = null)
    {
        var issues = new List<ModIssue>();

        // Index all mods by UniqueID (case-insensitive)
        var byId = new Dictionary<string, List<ModDescriptor>>(StringComparer.OrdinalIgnoreCase);
        foreach (ModDescriptor mod in mods)
        {
            if (mod.ParseError is not null)
            {
                if (mod.Enabled)
                {
                    issues.Add(new ModIssue(
                        Severity: IssueSeverity.Error,
                        Kind: IssueKind.InvalidManifest,
                        ModFolderPath: mod.FolderPath,
                        ModUniqueId: null,
                        ModName: mod.Name,
                        Message: $"Invalid manifest.json: {mod.ParseError}",
                        SuggestedFix: SuggestedFixKind.DisableThisMod));
                }
                continue;
            }

            if (string.IsNullOrWhiteSpace(mod.UniqueId))
            {
                if (mod.Enabled)
                {
                    issues.Add(new ModIssue(
                        Severity: IssueSeverity.Error,
                        Kind: IssueKind.InvalidManifest,
                        ModFolderPath: mod.FolderPath,
                        ModUniqueId: null,
                        ModName: mod.Name,
                        Message: "manifest.json is missing UniqueID.",
                        SuggestedFix: SuggestedFixKind.DisableThisMod));
                }
                continue;
            }

            if (!byId.TryGetValue(mod.UniqueId, out List<ModDescriptor>? list))
            {
                list = new List<ModDescriptor>();
                byId[mod.UniqueId] = list;
            }
            list.Add(mod);
        }

        // Check duplicate enabled UniqueIDs
        foreach ((string id, List<ModDescriptor> group) in byId)
        {
            List<ModDescriptor> enabledGroup = group.Where(m => m.Enabled).ToList();
            if (enabledGroup.Count <= 1)
                continue;

            ModDescriptor primary = enabledGroup[0];
            for (int i = 1; i < enabledGroup.Count; i++)
            {
                ModDescriptor dup = enabledGroup[i];
                issues.Add(new ModIssue(
                    Severity: IssueSeverity.Error,
                    Kind: IssueKind.DuplicateUniqueId,
                    ModFolderPath: dup.FolderPath,
                    ModUniqueId: id,
                    ModName: dup.Name,
                    Message: $"Duplicate mod UniqueID '{id}' (already loaded from '{Path.GetFileName(primary.FolderPath)}').",
                    SuggestedFix: SuggestedFixKind.DisableThisMod,
                    RelatedModUniqueId: primary.UniqueId,
                    RelatedModName: primary.Name,
                    RelatedModFolderPath: primary.FolderPath));
            }
        }

        // Check each enabled mod
        foreach (ModDescriptor mod in mods)
        {
            if (!mod.Enabled || mod.ParseError is not null || string.IsNullOrWhiteSpace(mod.UniqueId))
                continue;

            // Missing EntryDll on disk
            if (!string.IsNullOrWhiteSpace(mod.EntryDll))
            {
                string dllPath = Path.Combine(mod.FolderPath, mod.EntryDll);
                if (!File.Exists(dllPath))
                {
                    issues.Add(new ModIssue(
                        Severity: IssueSeverity.Error,
                        Kind: IssueKind.MissingEntryDll,
                        ModFolderPath: mod.FolderPath,
                        ModUniqueId: mod.UniqueId,
                        ModName: mod.Name,
                        Message: $"Missing entry DLL '{mod.EntryDll}'. Reinstall the compiled mod release.",
                        SuggestedFix: SuggestedFixKind.DisableThisMod));
                }
            }

            // Minimum SMAPI version
            if (installedSmapiVersion is not null
                && mod.MinimumApiVersion is not null
                && mod.MinimumApiVersion.Value > installedSmapiVersion.Value)
            {
                issues.Add(new ModIssue(
                    Severity: IssueSeverity.Error,
                    Kind: IssueKind.IncompatibleSmapiVersion,
                    ModFolderPath: mod.FolderPath,
                    ModUniqueId: mod.UniqueId,
                    ModName: mod.Name,
                    Message: $"Requires SMAPI {mod.MinimumApiVersionText ?? mod.MinimumApiVersion.Value.ToString()} or newer (installed: {installedSmapiVersion.Value}).",
                    SuggestedFix: SuggestedFixKind.DisableThisMod));
            }

            // Minimum Game version
            if (installedGameVersion is not null
                && mod.MinimumGameVersion is not null
                && mod.MinimumGameVersion.Value > installedGameVersion.Value)
            {
                issues.Add(new ModIssue(
                    Severity: IssueSeverity.Error,
                    Kind: IssueKind.IncompatibleGameVersion,
                    ModFolderPath: mod.FolderPath,
                    ModUniqueId: mod.UniqueId,
                    ModName: mod.Name,
                    Message: $"Requires Stardew Valley {mod.MinimumGameVersionText ?? mod.MinimumGameVersion.Value.ToString()} or newer (installed: {installedGameVersion.Value}).",
                    SuggestedFix: SuggestedFixKind.DisableThisMod));
            }

            // ContentPackFor + Dependencies
            if (mod.ContentPackFor is not null)
                CheckDependency(mod, mod.ContentPackFor, byId, issues);

            foreach (ModDependencyRef dep in mod.Dependencies)
            {
                if (!dep.IsRequired)
                    continue;

                // Avoid duplicating ContentPackFor if also listed in Dependencies
                if (mod.ContentPackFor is not null
                    && string.Equals(mod.ContentPackFor.UniqueId, dep.UniqueId, StringComparison.OrdinalIgnoreCase))
                    continue;

                CheckDependency(mod, dep, byId, issues);
            }
        }

        return issues;
    }

    private static void CheckDependency(
        ModDescriptor mod,
        ModDependencyRef dep,
        Dictionary<string, List<ModDescriptor>> byId,
        List<ModIssue> issues)
    {
        if (!byId.TryGetValue(dep.UniqueId, out List<ModDescriptor>? candidates) || candidates.Count == 0)
        {
            string label = dep.IsContentPackFor ? "content pack host" : "required mod";
            string verSuffix = dep.MinimumVersionText is not null ? $" (v{dep.MinimumVersionText}+)" : string.Empty;
            issues.Add(new ModIssue(
                Severity: IssueSeverity.Error,
                Kind: IssueKind.MissingDependency,
                ModFolderPath: mod.FolderPath,
                ModUniqueId: mod.UniqueId,
                ModName: mod.Name,
                Message: $"Missing {label} '{dep.UniqueId}'{verSuffix}.",
                SuggestedFix: SuggestedFixKind.DisableThisMod,
                RelatedModUniqueId: dep.UniqueId));
            return;
        }

        ModDescriptor? enabledMatch = candidates.FirstOrDefault(c => c.Enabled);
        if (enabledMatch is null)
        {
            ModDescriptor disabledMatch = candidates[0];
            issues.Add(new ModIssue(
                Severity: IssueSeverity.Error,
                Kind: IssueKind.DisabledDependency,
                ModFolderPath: mod.FolderPath,
                ModUniqueId: mod.UniqueId,
                ModName: mod.Name,
                Message: $"Required mod '{disabledMatch.Name}' ({disabledMatch.UniqueId}) is currently disabled.",
                SuggestedFix: SuggestedFixKind.EnableRelatedMod,
                RelatedModUniqueId: disabledMatch.UniqueId,
                RelatedModName: disabledMatch.Name,
                RelatedModFolderPath: disabledMatch.FolderPath));
            return;
        }

        if (dep.MinimumVersion is not null
            && enabledMatch.Version is not null
            && enabledMatch.Version.Value < dep.MinimumVersion.Value)
        {
            issues.Add(new ModIssue(
                Severity: IssueSeverity.Error,
                Kind: IssueKind.OutdatedDependency,
                ModFolderPath: mod.FolderPath,
                ModUniqueId: mod.UniqueId,
                ModName: mod.Name,
                Message: $"Requires '{enabledMatch.Name}' v{dep.MinimumVersionText ?? dep.MinimumVersion.Value.ToString()}+ (installed: v{enabledMatch.VersionText ?? enabledMatch.Version.Value.ToString()}).",
                SuggestedFix: SuggestedFixKind.DisableThisMod,
                RelatedModUniqueId: enabledMatch.UniqueId,
                RelatedModName: enabledMatch.Name,
                RelatedModFolderPath: enabledMatch.FolderPath));
        }
    }
}
