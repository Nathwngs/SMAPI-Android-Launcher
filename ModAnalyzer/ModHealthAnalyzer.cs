namespace ModAnalyzer;

/// <summary>
/// Single entry point combining manifest dependency checks and Content Patcher conflict scanning.
/// </summary>
public static class ModHealthAnalyzer
{
    /// <summary>Scan a Mods directory and return all dependency and conflict issues.</summary>
    public static ModAnalysisReport AnalyzeDirectory(
        string modsRootDir,
        IReadOnlySet<string>? disabledKeys = null,
        ModVersion? installedSmapiVersion = null,
        ModVersion? installedGameVersion = null)
    {
        List<ModDescriptor> mods = ManifestScanner.ScanDirectory(modsRootDir, disabledKeys);
        return Analyze(mods, installedSmapiVersion, installedGameVersion);
    }

    /// <summary>Analyze an already-scanned list of mods.</summary>
    public static ModAnalysisReport Analyze(
        IReadOnlyList<ModDescriptor> mods,
        ModVersion? installedSmapiVersion = null,
        ModVersion? installedGameVersion = null)
    {
        List<ModIssue> issues = ModDependencyAnalyzer.Analyze(mods, installedSmapiVersion, installedGameVersion);
        issues.AddRange(ContentPatcherConflictAnalyzer.Analyze(mods));

        // Sort Errors before Warnings, then by ModName for deterministic display.
        issues.Sort((a, b) =>
        {
            int sev = b.Severity.CompareTo(a.Severity);
            if (sev != 0) return sev;
            int modCmp = string.Compare(a.ModName, b.ModName, StringComparison.OrdinalIgnoreCase);
            if (modCmp != 0) return modCmp;
            return a.Kind.CompareTo(b.Kind);
        });

        return new ModAnalysisReport(mods, issues);
    }
}
