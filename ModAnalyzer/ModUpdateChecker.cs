using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace ModAnalyzer;

public enum ModCompatibilityLevel
{
    Ok,
    NeedsAttention,
    Incompatible
}

public sealed record ModUpdateInfo(
    string ModFolderPath,
    string UniqueId,
    string ModName,
    string? InstalledVersion,
    string? LatestVersion,
    string? DownloadUrl,
    string CompatibilityStatus,
    ModCompatibilityLevel CompatibilityLevel,
    string? CompatibilitySummary,
    string? BrokeIn)
{
    public bool HasUpdate => !string.IsNullOrWhiteSpace(LatestVersion);
    public bool HasCompatibilityAlert => CompatibilityLevel != ModCompatibilityLevel.Ok;
    public bool IsActionable => HasUpdate || HasCompatibilityAlert;
}

public sealed record ModUpdateReport(
    IReadOnlyList<ModUpdateInfo> Items,
    int CheckedModCount,
    string? ErrorMessage = null,
    int MatchedModCount = 0)
{
    public int UpdateCount => Items.Count(i => i.HasUpdate);
    public int IncompatibleCount => Items.Count(i => i.CompatibilityLevel == ModCompatibilityLevel.Incompatible);
    public int AttentionCount => Items.Count(i => i.CompatibilityLevel == ModCompatibilityLevel.NeedsAttention);
    public int UnmatchedModCount => Math.Max(0, CheckedModCount - MatchedModCount);
}

/// <summary>
/// Queries the official SMAPI web API (POST https://smapi.io/api/v3.0/mods) with Platform=Android
/// to fetch newer mod versions and compatibility warnings before launching the game.
/// </summary>
public static class ModUpdateChecker
{
    public const string DefaultEndpoint = "https://smapi.io/api/v3.0/mods";
    private const int ChunkSize = 100;

    private static readonly HttpClient SharedHttp = CreateDefaultClient();

    private static HttpClient CreateDefaultClient()
    {
        var client = new HttpClient
        {
            Timeout = TimeSpan.FromSeconds(15)
        };
        client.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("SMAPI-Android-Launcher", "2.4.1"));
        client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        return client;
    }

    public static async Task<ModUpdateReport> CheckUpdatesAsync(
        IReadOnlyList<ModDescriptor> mods,
        ModVersion? apiVersion = null,
        ModVersion? gameVersion = null,
        HttpClient? httpClient = null,
        string endpoint = DefaultEndpoint,
        CancellationToken cancellationToken = default)
    {
        var checkable = mods
            .Where(m => m.ParseError is null && !string.IsNullOrWhiteSpace(m.UniqueId))
            .ToList();

        if (checkable.Count == 0)
            return new ModUpdateReport(Array.Empty<ModUpdateInfo>(), 0);

        HttpClient client = httpClient ?? SharedHttp;
        var allItems = new List<ModUpdateInfo>();
        int matchedTotal = 0;

        try
        {
            for (int offset = 0; offset < checkable.Count; offset += ChunkSize)
            {
                List<ModDescriptor> chunk = checkable.Skip(offset).Take(ChunkSize).ToList();
                string payload = BuildRequestJson(chunk, apiVersion, gameVersion);

                using var request = new HttpRequestMessage(HttpMethod.Post, endpoint)
                {
                    Content = new StringContent(payload, Encoding.UTF8, "application/json")
                };

                using HttpResponseMessage response = await client.SendAsync(request, cancellationToken).ConfigureAwait(false);
                if (!response.IsSuccessStatusCode)
                {
                    return new ModUpdateReport(
                        allItems,
                        checkable.Count,
                        $"SMAPI API returned HTTP {(int)response.StatusCode}.",
                        matchedTotal);
                }

                string json = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
                var (chunkItems, chunkMatched) = ParseResponseJsonWithStats(json, chunk);
                allItems.AddRange(chunkItems);
                matchedTotal += chunkMatched;
            }
        }
        catch (OperationCanceledException)
        {
            return new ModUpdateReport(allItems, checkable.Count, "Update check timed out.", matchedTotal);
        }
        catch (Exception ex)
        {
            return new ModUpdateReport(allItems, checkable.Count, ex.Message, matchedTotal);
        }

        allItems.Sort((a, b) =>
        {
            int levelCmp = b.CompatibilityLevel.CompareTo(a.CompatibilityLevel);
            if (levelCmp != 0) return levelCmp;
            int updCmp = b.HasUpdate.CompareTo(a.HasUpdate);
            if (updCmp != 0) return updCmp;
            return string.Compare(a.ModName, b.ModName, StringComparison.OrdinalIgnoreCase);
        });

        return new ModUpdateReport(allItems, checkable.Count, null, matchedTotal);
    }

    public static string BuildRequestJson(
        IReadOnlyList<ModDescriptor> mods,
        ModVersion? apiVersion,
        ModVersion? gameVersion)
    {
        using var ms = new MemoryStream();
        using (var writer = new Utf8JsonWriter(ms))
        {
            writer.WriteStartObject();
            writer.WritePropertyName("mods");
            writer.WriteStartArray();
            foreach (ModDescriptor mod in mods)
            {
                if (string.IsNullOrWhiteSpace(mod.UniqueId))
                    continue;

                writer.WriteStartObject();
                writer.WriteString("id", mod.UniqueId);
                if (!string.IsNullOrWhiteSpace(mod.VersionText))
                    writer.WriteString("installedVersion", mod.VersionText);
                writer.WritePropertyName("updateKeys");
                writer.WriteStartArray();
                if (mod.UpdateKeys is not null)
                {
                    foreach (string key in mod.UpdateKeys)
                        writer.WriteStringValue(key);
                }
                writer.WriteEndArray();
                writer.WriteBoolean("isBroken", false);
                writer.WriteEndObject();
            }
            writer.WriteEndArray();

            writer.WriteString("apiVersion", (apiVersion ?? new ModVersion(4, 5, 2)).ToString());
            writer.WriteString("gameVersion", (gameVersion ?? new ModVersion(1, 6, 15)).ToString());
            writer.WriteString("platform", "Android");
            writer.WriteBoolean("includeExtendedMetadata", true);
            writer.WriteEndObject();
        }
        return Encoding.UTF8.GetString(ms.ToArray());
    }

    public static List<ModUpdateInfo> ParseResponseJson(
        string responseJson,
        IReadOnlyList<ModDescriptor> requestedMods) =>
        ParseResponseJsonWithStats(responseJson, requestedMods).Items;

    public static (List<ModUpdateInfo> Items, int MatchedCount) ParseResponseJsonWithStats(
        string responseJson,
        IReadOnlyList<ModDescriptor> requestedMods)
    {
        var results = new List<ModUpdateInfo>();
        int matchedCount = 0;
        if (string.IsNullOrWhiteSpace(responseJson))
            return (results, 0);

        var byId = new Dictionary<string, List<ModDescriptor>>(StringComparer.OrdinalIgnoreCase);
        foreach (ModDescriptor mod in requestedMods)
        {
            if (string.IsNullOrWhiteSpace(mod.UniqueId))
                continue;
            if (!byId.TryGetValue(mod.UniqueId, out List<ModDescriptor>? list))
            {
                list = new List<ModDescriptor>();
                byId[mod.UniqueId] = list;
            }
            list.Add(mod);
        }

        using JsonDocument doc = JsonDocument.Parse(responseJson);
        if (doc.RootElement.ValueKind != JsonValueKind.Array)
            return (results, 0);

        foreach (JsonElement entry in doc.RootElement.EnumerateArray())
        {
            if (entry.ValueKind != JsonValueKind.Object)
                continue;

            string? id = ManifestScanner.GetString(entry, "id");
            if (string.IsNullOrWhiteSpace(id) || !byId.TryGetValue(id, out List<ModDescriptor>? localMods))
                continue;

            string? latestVersion = null;
            string? downloadUrl = null;
            bool hasUpdateObj = false;
            if (ManifestScanner.TryGetProperty(entry, "suggestedUpdate", out JsonElement updEl)
                && updEl.ValueKind == JsonValueKind.Object)
            {
                hasUpdateObj = true;
                latestVersion = ManifestScanner.GetString(updEl, "version");
                downloadUrl = ManifestScanner.GetString(updEl, "url");
            }

            string compatStatus = "Unknown";
            string? compatSummary = null;
            string? brokeIn = null;
            string? fallbackUrl = null;
            bool hasKnownMeta = false;

            if (ManifestScanner.TryGetProperty(entry, "metadata", out JsonElement metaEl)
                && metaEl.ValueKind == JsonValueKind.Object)
            {
                string? rawStatus = ManifestScanner.GetString(metaEl, "compatibilityStatus");
                compatStatus = rawStatus ?? "Unknown";
                compatSummary = ManifestScanner.GetString(metaEl, "compatibilitySummary");
                brokeIn = ManifestScanner.GetString(metaEl, "brokeIn");

                fallbackUrl = ExtractUrl(metaEl, "unofficial")
                    ?? ExtractUrl(metaEl, "main")
                    ?? ManifestScanner.GetString(metaEl, "customUrl");

                hasKnownMeta = !string.IsNullOrWhiteSpace(fallbackUrl)
                    || (!string.IsNullOrWhiteSpace(rawStatus)
                        && !string.Equals(rawStatus, "Unknown", StringComparison.OrdinalIgnoreCase));
            }

            if (hasUpdateObj || hasKnownMeta)
                matchedCount += localMods.Count;

            ModCompatibilityLevel level = ClassifyCompatibility(compatStatus);
            string? resolvedUrl = !string.IsNullOrWhiteSpace(downloadUrl) ? downloadUrl : fallbackUrl;

            foreach (ModDescriptor mod in localMods)
            {
                var info = new ModUpdateInfo(
                    ModFolderPath: mod.FolderPath,
                    UniqueId: id,
                    ModName: mod.Name,
                    InstalledVersion: mod.VersionText,
                    LatestVersion: latestVersion,
                    DownloadUrl: resolvedUrl,
                    CompatibilityStatus: compatStatus,
                    CompatibilityLevel: level,
                    CompatibilitySummary: compatSummary,
                    BrokeIn: brokeIn);

                if (info.IsActionable)
                    results.Add(info);
            }
        }

        return (results, matchedCount);
    }

    private static string? ExtractUrl(JsonElement parent, string propertyName)
    {
        if (ManifestScanner.TryGetProperty(parent, propertyName, out JsonElement child)
            && child.ValueKind == JsonValueKind.Object)
            return ManifestScanner.GetString(child, "url");
        return null;
    }

    private static ModCompatibilityLevel ClassifyCompatibility(string status) =>
        status.ToLowerInvariant() switch
        {
            "broken" or "abandoned" or "obsolete" => ModCompatibilityLevel.Incompatible,
            "unofficial" or "workaround" or "optional" => ModCompatibilityLevel.NeedsAttention,
            _ => ModCompatibilityLevel.Ok
        };
}
