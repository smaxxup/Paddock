using System.Text.Json;
using System.Text.Json.Nodes;

namespace Paddock.Core.Updates;

public sealed record ReleaseInfo(Version Version, string Tag, string PageUrl);

/// <summary>
/// Reads GitHub's "latest release" answer. Only the version and the release page are used; nothing is
/// downloaded or installed – the user gets a hint and opens the page themselves.
/// </summary>
public static class UpdateCheck
{
    public const string Repository = "smaxxup/Paddock";
    public static readonly Uri LatestReleaseApi = new($"https://api.github.com/repos/{Repository}/releases/latest");
    private const string ReleasePagePrefix = $"https://github.com/{Repository}/releases/";

    /// <summary>"v0.3.4" / "0.3.4" → 0.3.4; pre-release tags ("v0.4.0-beta.1") and junk → null.</summary>
    public static Version? ParseTag(string? tag)
    {
        var t = tag?.Trim() ?? "";
        if (t.StartsWith('v') || t.StartsWith('V')) t = t[1..];
        if (t.Contains('-') || t.Contains('+')) return null;
        return Version.TryParse(t, out var v) && t.Count(c => c == '.') >= 1 ? Normalize(v) : null;
    }

    /// <summary>The release from the API answer; null for drafts, pre-releases or an unexpected page address.</summary>
    public static ReleaseInfo? Parse(string json)
    {
        JsonNode? root;
        try { root = JsonNode.Parse(json); }
        catch (JsonException) { return null; }
        if (root is not JsonObject o) return null;
        if (o["draft"]?.GetValueKind() == JsonValueKind.True || o["prerelease"]?.GetValueKind() == JsonValueKind.True) return null;
        var tag = o["tag_name"]?.GetValueKind() == JsonValueKind.String ? o["tag_name"]!.GetValue<string>() : null;
        var page = o["html_url"]?.GetValueKind() == JsonValueKind.String ? o["html_url"]!.GetValue<string>() : null;
        // Only ever open this repository's release page, whatever the answer says.
        if (ParseTag(tag) is not { } version || page is null || !page.StartsWith(ReleasePagePrefix, StringComparison.Ordinal)) return null;
        return new ReleaseInfo(version, tag!, page);
    }

    public static bool IsNewer(ReleaseInfo release, Version current) => release.Version > Normalize(current);

    /// <summary>Compares 0.3.4 and 0.3.4.0 as equal.</summary>
    private static Version Normalize(Version v) => new(v.Major, v.Minor, Math.Max(0, v.Build), Math.Max(0, v.Revision));
}
