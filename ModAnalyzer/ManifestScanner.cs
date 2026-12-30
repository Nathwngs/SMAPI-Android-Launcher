using System.Text.Json;

namespace ModAnalyzer;

/// <summary>
/// Scans a Mods directory and parses each mod's manifest.json with SMAPI-compatible relaxed JSON rules
/// (comments, trailing commas, UTF-8 BOM, case-insensitive property names).
/// </summary>
public static class ManifestScanner
{
    internal static readonly JsonDocumentOptions RelaxedJsonOptions = new()
    {
        CommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true
    };

    /// <summary>Scan <paramref name="modsRootDir"/> recursively for manifest.json files.</summary>
    public static List<ModDescriptor> ScanDirectory(
        string modsRootDir,
        IReadOnlySet<string>? disabledKeys = null)
    {
        var manifestPaths = new List<string>();
        FindManifestFiles(modsRootDir, modsRootDir, manifestPaths);

        var result = new List<ModDescriptor>(manifestPaths.Count);
        foreach (string manifestPath in manifestPaths)
            result.Add(ParseManifest(manifestPath, modsRootDir, disabledKeys));
        return result;
    }

    public static ModDescriptor ParseManifest(
        string manifestPath,
        string? modsRootDir = null,
        IReadOnlySet<string>? disabledKeys = null)
    {
        string folderPath = Path.GetDirectoryName(manifestPath) ?? string.Empty;
        string folderName = Path.GetFileName(folderPath);
        bool legacyDisabled = folderName.StartsWith('.');

        try
        {
            using FileStream stream = File.OpenRead(manifestPath);
            using JsonDocument doc = JsonDocument.Parse(stream, RelaxedJsonOptions);
            JsonElement root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
                return CreateInvalid(folderPath, manifestPath, folderName, !legacyDisabled, "manifest.json root is not a JSON object");

            string? uniqueId = GetString(root, "UniqueID")?.Trim();
            string name = GetString(root, "Name")?.Trim() ?? folderName;
            string? entryDll = GetString(root, "EntryDll")?.Trim();

            ModVersion? version = null;
            string? versionText = null;
            if (TryGetProperty(root, "Version", out JsonElement verEl))
            {
                if (ModVersion.TryParseJson(verEl, out ModVersion parsed, out string? text))
                    version = parsed;
                versionText = text;
            }

            ModVersion? minApi = null;
            string? minApiText = null;
            if (TryGetProperty(root, "MinimumApiVersion", out JsonElement apiEl))
            {
                if (ModVersion.TryParseJson(apiEl, out ModVersion parsed, out string? text))
                    minApi = parsed;
                minApiText = text;
            }

            ModVersion? minGame = null;
            string? minGameText = null;
            if (TryGetProperty(root, "MinimumGameVersion", out JsonElement gameEl))
            {
                if (ModVersion.TryParseJson(gameEl, out ModVersion parsed, out string? text))
                    minGame = parsed;
                minGameText = text;
            }

            ModDependencyRef? contentPackFor = null;
            if (TryGetProperty(root, "ContentPackFor", out JsonElement cpEl) && cpEl.ValueKind == JsonValueKind.Object)
            {
                string? cpId = GetString(cpEl, "UniqueID")?.Trim();
                if (!string.IsNullOrWhiteSpace(cpId))
                {
                    ModVersion? cpMinVer = null;
                    string? cpMinText = null;
                    if (TryGetProperty(cpEl, "MinimumVersion", out JsonElement cpMinEl))
                    {
                        if (ModVersion.TryParseJson(cpMinEl, out ModVersion parsed, out string? text))
                            cpMinVer = parsed;
                        cpMinText = text;
                    }
                    contentPackFor = new ModDependencyRef(cpId, cpMinText, cpMinVer, IsRequired: true, IsContentPackFor: true);
                }
            }

            var dependencies = new List<ModDependencyRef>();
            if (TryGetProperty(root, "Dependencies", out JsonElement depsEl) && depsEl.ValueKind == JsonValueKind.Array)
            {
                foreach (JsonElement dep in depsEl.EnumerateArray())
                {
                    if (dep.ValueKind != JsonValueKind.Object)
                        continue;

                    string? depId = GetString(dep, "UniqueID")?.Trim();
                    if (string.IsNullOrWhiteSpace(depId))
                        continue;

                    // SMAPI defaults IsRequired to true when omitted.
                    bool isRequired = GetBool(dep, "IsRequired") ?? true;

                    ModVersion? depMinVer = null;
                    string? depMinText = null;
                    if (TryGetProperty(dep, "MinimumVersion", out JsonElement depMinEl))
                    {
                        if (ModVersion.TryParseJson(depMinEl, out ModVersion parsed, out string? text))
                            depMinVer = parsed;
                        depMinText = text;
                    }

                    dependencies.Add(new ModDependencyRef(depId, depMinText, depMinVer, isRequired));
                }
            }

            var updateKeys = new List<string>();
            if (TryGetProperty(root, "UpdateKeys", out JsonElement keysEl) && keysEl.ValueKind == JsonValueKind.Array)
            {
                foreach (JsonElement keyEl in keysEl.EnumerateArray())
                {
                    if (keyEl.ValueKind == JsonValueKind.String)
                    {
                        string? k = keyEl.GetString()?.Trim();
                        if (!string.IsNullOrWhiteSpace(k))
                            updateKeys.Add(k);
                    }
                }
            }

            bool enabled = !legacyDisabled && !IsDisabledByKeys(uniqueId, folderPath, modsRootDir, disabledKeys);

            return new ModDescriptor(
                FolderPath: folderPath,
                ManifestPath: manifestPath,
                UniqueId: string.IsNullOrWhiteSpace(uniqueId) ? null : uniqueId,
                Name: string.IsNullOrWhiteSpace(name) ? folderName : name,
                VersionText: versionText,
                Version: version,
                MinimumApiVersionText: minApiText,
                MinimumApiVersion: minApi,
                MinimumGameVersionText: minGameText,
                MinimumGameVersion: minGame,
                EntryDll: string.IsNullOrWhiteSpace(entryDll) ? null : entryDll,
                ContentPackFor: contentPackFor,
                Dependencies: dependencies,
                Enabled: enabled,
                UpdateKeys: updateKeys);
        }
        catch (Exception ex)
        {
            return CreateInvalid(folderPath, manifestPath, folderName, !legacyDisabled, ex.Message);
        }
    }

    private static ModDescriptor CreateInvalid(
        string folderPath,
        string manifestPath,
        string folderName,
        bool enabled,
        string error)
    {
        return new ModDescriptor(
            FolderPath: folderPath,
            ManifestPath: manifestPath,
            UniqueId: null,
            Name: folderName,
            VersionText: null,
            Version: null,
            MinimumApiVersionText: null,
            MinimumApiVersion: null,
            MinimumGameVersionText: null,
            MinimumGameVersion: null,
            EntryDll: null,
            ContentPackFor: null,
            Dependencies: Array.Empty<ModDependencyRef>(),
            Enabled: enabled,
            ParseError: error);
    }

    private static void FindManifestFiles(string currentDir, string modsRootDir, List<string> results)
    {
        if (!Directory.Exists(currentDir))
            return;

        if (!string.Equals(currentDir, modsRootDir, StringComparison.OrdinalIgnoreCase))
        {
            string candidate = Path.Combine(currentDir, "manifest.json");
            if (File.Exists(candidate))
            {
                results.Add(candidate);
                return;
            }
        }

        string[] subdirs;
        try
        {
            subdirs = Directory.GetDirectories(currentDir);
        }
        catch
        {
            return;
        }

        foreach (string subdir in subdirs)
            FindManifestFiles(subdir, modsRootDir, results);
    }

    private static bool IsDisabledByKeys(
        string? uniqueId,
        string folderPath,
        string? modsRootDir,
        IReadOnlySet<string>? disabledKeys)
    {
        if (disabledKeys is null || disabledKeys.Count == 0)
            return false;

        if (!string.IsNullOrWhiteSpace(uniqueId) && disabledKeys.Contains(NormalizeKey(uniqueId)))
            return true;

        string folderName = Path.GetFileName(folderPath);
        if (disabledKeys.Contains(NormalizeKey(folderName)))
            return true;

        if (!string.IsNullOrWhiteSpace(modsRootDir))
        {
            try
            {
                string rel = Path.GetRelativePath(modsRootDir, folderPath);
                if (disabledKeys.Contains(NormalizeKey(rel)))
                    return true;
            }
            catch
            {
                // Ignore invalid relative path
            }
        }

        return false;
    }

    private static string NormalizeKey(string key) =>
        key.Trim().Replace('\\', '/').TrimEnd('/');

    internal static bool TryGetProperty(JsonElement obj, string name, out JsonElement value)
    {
        foreach (JsonProperty prop in obj.EnumerateObject())
        {
            if (string.Equals(prop.Name, name, StringComparison.OrdinalIgnoreCase))
            {
                value = prop.Value;
                return true;
            }
        }
        value = default;
        return false;
    }

    internal static string? GetString(JsonElement obj, string name)
    {
        return TryGetProperty(obj, name, out JsonElement el) && el.ValueKind == JsonValueKind.String
            ? el.GetString()
            : null;
    }

    internal static bool? GetBool(JsonElement obj, string name)
    {
        if (!TryGetProperty(obj, name, out JsonElement el))
            return null;
        if (el.ValueKind == JsonValueKind.True) return true;
        if (el.ValueKind == JsonValueKind.False) return false;
        if (el.ValueKind == JsonValueKind.String && bool.TryParse(el.GetString(), out bool parsed))
            return parsed;
        return null;
    }
}
