using System.Text.Json;

namespace Cuktech.Core.Updates;

public sealed record ReleaseUpdateInfo(
    bool IsUpdateAvailable,
    Version CurrentVersion,
    Version LatestVersion,
    string TagName,
    string ReleaseTitle,
    string ReleaseNotes,
    string ReleasePageUrl,
    DateTimeOffset? PublishedAt,
    string? AssetName,
    string? AssetDownloadUrl,
    long AssetSizeBytes,
    string? AssetSha256
);

/// <summary>
/// Pure SemVer parser and GitHub Releases API JSON parser (unit-testable, zero UI/OS dependencies).
/// </summary>
public static class ReleaseMetadataParser
{
    public static Version NormalizeVersion(Version? v)
    {
        if (v is null) return new Version(1, 0, 0);
        return new Version(
            Math.Max(0, v.Major),
            Math.Max(0, v.Minor),
            Math.Max(0, v.Build));
    }

    public static bool TryParseVersionTag(string? tag, out Version version)
    {
        version = new Version(0, 0, 0);
        if (string.IsNullOrWhiteSpace(tag))
            return false;

        string s = tag.Trim();
        if (s.StartsWith('v') || s.StartsWith('V'))
            s = s[1..];

        // Strip pre-release or build metadata suffixes (e.g., 1.2.0-rc1+abc)
        int suffixIdx = s.IndexOfAny(['-', '+']);
        if (suffixIdx >= 0)
            s = s[..suffixIdx];

        var parts = s.Split('.', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < 2 || parts.Length > 4)
            return false;

        if (!int.TryParse(parts[0], out int major) || major < 0) return false;
        if (!int.TryParse(parts[1], out int minor) || minor < 0) return false;
        int patch = 0;
        if (parts.Length >= 3 && (!int.TryParse(parts[2], out patch) || patch < 0))
            return false;

        version = new Version(major, minor, patch);
        return true;
    }

    public static string? ExtractSha256Hex(string? digest)
    {
        if (string.IsNullOrWhiteSpace(digest))
            return null;

        string s = digest.Trim();
        if (s.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase))
            s = s[7..].Trim();

        if (s.Length != 64)
            return null;

        foreach (char c in s)
        {
            bool isHex = (c >= '0' && c <= '9') || (c >= 'a' && c <= 'f') || (c >= 'A' && c <= 'F');
            if (!isHex) return null;
        }
        return s.ToLowerInvariant();
    }

    public static ReleaseUpdateInfo ParseGitHubLatestRelease(
        string json,
        Version currentVersion,
        string preferredAssetName = "Cuktech10UltraMonitor.exe")
    {
        var cur = NormalizeVersion(currentVersion);
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;

        string tagName = root.TryGetProperty("tag_name", out var tagEl) ? (tagEl.GetString() ?? "") : "";
        if (!TryParseVersionTag(tagName, out var latest))
            throw new FormatException($"Unrecognized GitHub release tag: '{tagName}'");

        string title = root.TryGetProperty("name", out var nameEl) ? (nameEl.GetString() ?? tagName) : tagName;
        string body = root.TryGetProperty("body", out var bodyEl) ? (bodyEl.GetString() ?? "") : "";
        string htmlUrl = root.TryGetProperty("html_url", out var urlEl) ? (urlEl.GetString() ?? "") : "";

        DateTimeOffset? publishedAt = null;
        if (root.TryGetProperty("published_at", out var pubEl) &&
            DateTimeOffset.TryParse(pubEl.GetString(), out var dt))
        {
            publishedAt = dt;
        }

        string? assetName = null;
        string? downloadUrl = null;
        long assetSize = 0;
        string? assetSha256 = null;

        if (root.TryGetProperty("assets", out var assetsEl) && assetsEl.ValueKind == JsonValueKind.Array)
        {
            JsonElement? chosen = null;
            foreach (var asset in assetsEl.EnumerateArray())
            {
                string n = asset.TryGetProperty("name", out var an) ? (an.GetString() ?? "") : "";
                if (string.Equals(n, preferredAssetName, StringComparison.OrdinalIgnoreCase))
                {
                    chosen = asset;
                    break;
                }
                if (chosen is null && n.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                {
                    chosen = asset;
                }
            }

            if (chosen.HasValue)
            {
                var a = chosen.Value;
                assetName = a.TryGetProperty("name", out var an) ? an.GetString() : null;
                downloadUrl = a.TryGetProperty("browser_download_url", out var dl) ? dl.GetString() : null;
                assetSize = a.TryGetProperty("size", out var sz) && sz.TryGetInt64(out long l) ? l : 0;
                string? rawDigest = a.TryGetProperty("digest", out var dg) ? dg.GetString() : null;
                assetSha256 = ExtractSha256Hex(rawDigest);
            }
        }

        return new ReleaseUpdateInfo(
            IsUpdateAvailable: latest > cur,
            CurrentVersion: cur,
            LatestVersion: latest,
            TagName: tagName,
            ReleaseTitle: title,
            ReleaseNotes: body,
            ReleasePageUrl: htmlUrl,
            PublishedAt: publishedAt,
            AssetName: assetName,
            AssetDownloadUrl: downloadUrl,
            AssetSizeBytes: assetSize,
            AssetSha256: assetSha256
        );
    }
}
