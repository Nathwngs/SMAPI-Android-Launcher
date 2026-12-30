namespace ModAnalyzer;

/// <summary>
/// Safe bidirectional mapping between Android DocumentsProvider document IDs and
/// filesystem paths under the SMAPI app files root. Enforces strict containment to
/// prevent path-traversal attacks across the SAF trust boundary.
/// </summary>
public static class DocumentPathMapper
{
    public const string RootDocumentId = "smapi_root";

    public static bool TryResolvePath(string rootDir, string? documentId, out string fullPath)
    {
        fullPath = string.Empty;
        if (string.IsNullOrWhiteSpace(rootDir) || string.IsNullOrWhiteSpace(documentId))
            return false;

        if (documentId.IndexOf('\0') >= 0 || documentId.Contains('\\'))
            return false;

        string rootFull = NormalizeDir(rootDir);

        if (string.Equals(documentId, RootDocumentId, StringComparison.Ordinal))
        {
            fullPath = rootFull;
            return true;
        }

        string prefix = RootDocumentId + "/";
        if (!documentId.StartsWith(prefix, StringComparison.Ordinal))
            return false;

        string rel = documentId[prefix.Length..];
        if (rel.Length == 0 || rel.StartsWith('/') || rel.Contains("..", StringComparison.Ordinal))
            return false;

        string combined = Path.Combine(rootFull, rel.Replace('/', Path.DirectorySeparatorChar));
        string candidate;
        try
        {
            candidate = Path.GetFullPath(combined);
        }
        catch
        {
            return false;
        }

        if (!IsSameOrUnder(rootFull, candidate))
            return false;

        fullPath = candidate;
        return true;
    }

    public static bool TryBuildDocumentId(string rootDir, string? fullPath, out string documentId)
    {
        documentId = string.Empty;
        if (string.IsNullOrWhiteSpace(rootDir) || string.IsNullOrWhiteSpace(fullPath))
            return false;

        string rootFull = NormalizeDir(rootDir);
        string targetFull;
        try
        {
            targetFull = Path.GetFullPath(fullPath).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        }
        catch
        {
            return false;
        }

        if (string.Equals(rootFull, targetFull, StringComparison.OrdinalIgnoreCase))
        {
            documentId = RootDocumentId;
            return true;
        }

        if (!IsSameOrUnder(rootFull, targetFull))
            return false;

        string rel = Path.GetRelativePath(rootFull, targetFull).Replace('\\', '/');
        if (rel == "." || rel.StartsWith("..", StringComparison.Ordinal))
            return false;

        documentId = RootDocumentId + "/" + rel;
        return true;
    }

    public static bool IsRootDocument(string? documentId) =>
        string.Equals(documentId, RootDocumentId, StringComparison.Ordinal);

    public static bool IsValidSingleName(string? displayName)
    {
        if (string.IsNullOrWhiteSpace(displayName))
            return false;

        string trimmed = displayName.Trim();
        if (trimmed is "." or "..")
            return false;

        if (trimmed.IndexOfAny(['/', '\\', '\0']) >= 0)
            return false;

        return true;
    }

    public static bool IsChildDocument(string rootDir, string? parentDocumentId, string? documentId)
    {
        if (!TryResolvePath(rootDir, parentDocumentId, out string parentFull))
            return false;
        if (!TryResolvePath(rootDir, documentId, out string childFull))
            return false;

        return IsSameOrUnder(parentFull, childFull);
    }

    /// <summary>
    /// Build the ordered document ID path from <paramref name="parentDocumentId"/> (or root when null)
    /// down to <paramref name="childDocumentId"/> for Android DocumentsProvider.FindDocumentPath.
    /// </summary>
    public static List<string>? BuildDocumentPath(
        string rootDir,
        string? parentDocumentId,
        string? childDocumentId)
    {
        string startId = string.IsNullOrWhiteSpace(parentDocumentId) ? RootDocumentId : parentDocumentId;
        if (!TryResolvePath(rootDir, startId, out string startFull))
            return null;
        if (!TryResolvePath(rootDir, childDocumentId, out string childFull))
            return null;
        if (!IsSameOrUnder(startFull, childFull))
            return null;

        var path = new List<string> { startId };
        if (string.Equals(startFull, childFull, StringComparison.OrdinalIgnoreCase))
            return path;

        string rel = Path.GetRelativePath(startFull, childFull).Replace('\\', '/');
        string current = startId;
        foreach (string segment in rel.Split('/', StringSplitOptions.RemoveEmptyEntries))
        {
            current = current + "/" + segment;
            path.Add(current);
        }

        return path;
    }

    public static string PickUniquePath(string parentDir, string displayName, bool isDirectory)
    {
        string trimmed = displayName.Trim();
        string candidate = Path.Combine(parentDir, trimmed);
        if (!File.Exists(candidate) && !Directory.Exists(candidate))
            return candidate;

        string stem = isDirectory ? trimmed : Path.GetFileNameWithoutExtension(trimmed);
        string ext = isDirectory ? string.Empty : Path.GetExtension(trimmed);

        for (int i = 1; i <= 9999; i++)
        {
            string next = Path.Combine(parentDir, $"{stem} ({i}){ext}");
            if (!File.Exists(next) && !Directory.Exists(next))
                return next;
        }

        return Path.Combine(parentDir, $"{stem}_{Guid.NewGuid():N}{ext}");
    }

    private static string NormalizeDir(string dir) =>
        Path.GetFullPath(dir).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);

    private static bool IsSameOrUnder(string parentFull, string candidateFull)
    {
        if (string.Equals(parentFull, candidateFull, StringComparison.OrdinalIgnoreCase))
            return true;

        string prefix = parentFull + Path.DirectorySeparatorChar;
        return candidateFull.StartsWith(prefix, StringComparison.OrdinalIgnoreCase);
    }
}
