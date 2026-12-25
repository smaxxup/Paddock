namespace Paddock.Core;

/// <summary>
/// Expands environment variables and known-folder tokens such as {Downloads} or {Desktop}.
/// Tokens matter because users relocate these folders (e.g. Downloads on another drive),
/// so "%USERPROFILE%\Downloads" is often wrong. The host registers the real locations at startup.
/// </summary>
public static class PathExpander
{
    private static readonly Dictionary<string, string> Tokens = new(StringComparer.OrdinalIgnoreCase);

    public static void Register(string token, string path)
    {
        if (!string.IsNullOrWhiteSpace(path)) Tokens[token] = path;
    }

    /// <summary>
    /// "{Downloads}" if <paramref name="path"/> is a known folder – at its real location or at the default one in the
    /// user profile (what other programs often stored before the folder was moved); otherwise the path unchanged.
    /// </summary>
    public static string Tokenize(string path, string? userProfile = null)
    {
        userProfile ??= Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var normalized = Normalize(path);
        foreach (var (token, value) in Tokens)
        {
            var defaultLocation = Path.Combine(userProfile, token == "Screenshots" ? Path.Combine("Pictures", "Screenshots") : token);
            if (normalized == Normalize(value) || normalized == Normalize(defaultLocation)) return "{" + token + "}";
        }
        return path;
    }

    private static string Normalize(string path) => path.Trim().TrimEnd('\\', '/').ToUpperInvariant();

    public static string Expand(string path)
    {
        var result = path;
        foreach (var (token, value) in Tokens)
            result = result.Replace("{" + token + "}", value, StringComparison.OrdinalIgnoreCase);
        return Environment.ExpandEnvironmentVariables(result);
    }
}
