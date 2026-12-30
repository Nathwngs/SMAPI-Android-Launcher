using System.Text.Json;

namespace ModAnalyzer;

/// <summary>
/// Semantic version parser and comparer supporting SMAPI manifest formats:
/// "1.6", "1.6.15-beta.1+build", and legacy object form { MajorVersion, MinorVersion, PatchVersion, Build }.
/// </summary>
public readonly struct ModVersion : IComparable<ModVersion>, IEquatable<ModVersion>
{
    public int Major { get; }
    public int Minor { get; }
    public int Patch { get; }
    public string? Prerelease { get; }

    public ModVersion(int major, int minor, int patch, string? prerelease = null)
    {
        Major = major;
        Minor = minor;
        Patch = patch;
        Prerelease = string.IsNullOrWhiteSpace(prerelease) ? null : prerelease.Trim();
    }

    public static bool TryParse(string? raw, out ModVersion version)
    {
        version = default;
        if (string.IsNullOrWhiteSpace(raw))
            return false;

        string s = raw.Trim();

        // Strip build metadata (+...)
        int plus = s.IndexOf('+');
        if (plus >= 0)
            s = s[..plus];

        // Extract prerelease (-...)
        string? prerelease = null;
        int dash = s.IndexOf('-');
        if (dash >= 0)
        {
            prerelease = s[(dash + 1)..];
            s = s[..dash];
        }

        string[] parts = s.Split('.');
        if (parts.Length is < 1 or > 4)
            return false;

        if (!int.TryParse(parts[0], out int major) || major < 0)
            return false;

        int minor = 0;
        if (parts.Length >= 2 && (!int.TryParse(parts[1], out minor) || minor < 0))
            return false;

        int patch = 0;
        if (parts.Length >= 3 && (!int.TryParse(parts[2], out patch) || patch < 0))
            return false;

        // Accept 4-part versions (e.g. game 1.6.15.3) by ignoring non-negative 4th part if non-standard
        if (parts.Length == 4 && (!int.TryParse(parts[3], out int rev) || rev < 0))
            return false;

        version = new ModVersion(major, minor, patch, prerelease);
        return true;
    }

    public static bool TryParseJson(JsonElement element, out ModVersion version, out string? displayText)
    {
        version = default;
        displayText = null;

        if (element.ValueKind == JsonValueKind.String)
        {
            displayText = element.GetString()?.Trim();
            return TryParse(displayText, out version);
        }

        if (element.ValueKind == JsonValueKind.Object)
        {
            int major = GetIntProperty(element, "MajorVersion") ?? 0;
            int minor = GetIntProperty(element, "MinorVersion") ?? 0;
            int patch = GetIntProperty(element, "PatchVersion") ?? 0;
            string? build = GetStringProperty(element, "Build");
            version = new ModVersion(major, minor, patch, build);
            displayText = version.ToString();
            return true;
        }

        return false;
    }

    public int CompareTo(ModVersion other)
    {
        int cmp = Major.CompareTo(other.Major);
        if (cmp != 0) return cmp;
        cmp = Minor.CompareTo(other.Minor);
        if (cmp != 0) return cmp;
        cmp = Patch.CompareTo(other.Patch);
        if (cmp != 0) return cmp;

        // Release > prerelease (SemVer 2.0)
        if (Prerelease is null && other.Prerelease is null) return 0;
        if (Prerelease is null) return 1;
        if (other.Prerelease is null) return -1;

        string[] aParts = Prerelease.Split('.');
        string[] bParts = other.Prerelease.Split('.');
        int len = Math.Min(aParts.Length, bParts.Length);
        for (int i = 0; i < len; i++)
        {
            bool aNum = int.TryParse(aParts[i], out int aVal);
            bool bNum = int.TryParse(bParts[i], out int bVal);
            if (aNum && bNum)
                cmp = aVal.CompareTo(bVal);
            else if (aNum != bNum)
                cmp = aNum ? -1 : 1;
            else
                cmp = string.Compare(aParts[i], bParts[i], StringComparison.OrdinalIgnoreCase);

            if (cmp != 0)
                return cmp;
        }

        return aParts.Length.CompareTo(bParts.Length);
    }

    public bool Equals(ModVersion other) => CompareTo(other) == 0;
    public override bool Equals(object? obj) => obj is ModVersion other && Equals(other);
    public override int GetHashCode() => HashCode.Combine(Major, Minor, Patch, Prerelease?.ToLowerInvariant());

    public static bool operator <(ModVersion left, ModVersion right) => left.CompareTo(right) < 0;
    public static bool operator >(ModVersion left, ModVersion right) => left.CompareTo(right) > 0;
    public static bool operator <=(ModVersion left, ModVersion right) => left.CompareTo(right) <= 0;
    public static bool operator >=(ModVersion left, ModVersion right) => left.CompareTo(right) >= 0;

    public override string ToString() =>
        Prerelease is null
            ? $"{Major}.{Minor}.{Patch}"
            : $"{Major}.{Minor}.{Patch}-{Prerelease}";

    private static int? GetIntProperty(JsonElement obj, string name)
    {
        foreach (JsonProperty prop in obj.EnumerateObject())
        {
            if (string.Equals(prop.Name, name, StringComparison.OrdinalIgnoreCase)
                && prop.Value.ValueKind == JsonValueKind.Number
                && prop.Value.TryGetInt32(out int val))
                return val;
        }
        return null;
    }

    private static string? GetStringProperty(JsonElement obj, string name)
    {
        foreach (JsonProperty prop in obj.EnumerateObject())
        {
            if (string.Equals(prop.Name, name, StringComparison.OrdinalIgnoreCase)
                && prop.Value.ValueKind == JsonValueKind.String)
                return prop.Value.GetString();
        }
        return null;
    }
}
