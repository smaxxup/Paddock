using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Paddock.Widgets;

public sealed class GamesConfig
{
    public List<string> Sources { get; set; } = ["steam", "epic", "gog"];
    /// <summary>"lastPlayed" or "name".</summary>
    public string Sort { get; set; } = "lastPlayed";
    public bool ShowCovers { get; set; } = true;
    /// <summary>0 = all.</summary>
    public int Max { get; set; }
}

/// <param name="Launch">URI or executable path started with the shell.</param>
/// <param name="Cover">Cover image path, or null (then the executable's icon is shown).</param>
/// <param name="IconSource">Executable whose icon can be shown when there is no cover.</param>
public sealed record GameEntry(string Store, string Id, string Name, string Launch, string? Cover, string? IconSource, DateTimeOffset? LastPlayed);

/// <summary>Minimal reader for Valve's text KeyValues format (libraryfolders.vdf, appmanifest_*.acf).</summary>
public static class Vdf
{
    public sealed class Node
    {
        public Dictionary<string, string> Values { get; } = new(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, Node> Children { get; } = new(StringComparer.OrdinalIgnoreCase);
        public string? this[string key] => Values.GetValueOrDefault(key);
        public Node? Child(string key) => Children.GetValueOrDefault(key);
    }

    public static Node Parse(string text)
    {
        var root = new Node();
        var stack = new Stack<Node>();
        stack.Push(root);
        string? pendingKey = null;
        var i = 0;
        while (i < text.Length)
        {
            var c = text[i];
            if (char.IsWhiteSpace(c)) { i++; continue; }
            if (c == '/' && i + 1 < text.Length && text[i + 1] == '/') { while (i < text.Length && text[i] != '\n') i++; continue; }
            if (c == '{')
            {
                var child = new Node();
                if (pendingKey is not null) stack.Peek().Children[pendingKey] = child;
                stack.Push(child);
                pendingKey = null;
                i++;
                continue;
            }
            if (c == '}')
            {
                if (stack.Count > 1) stack.Pop();
                pendingKey = null;
                i++;
                continue;
            }
            var token = ReadToken(text, ref i);
            if (pendingKey is null) pendingKey = token;
            else
            {
                stack.Peek().Values[pendingKey] = token;
                pendingKey = null;
            }
        }
        return root;
    }

    private static string ReadToken(string text, ref int i)
    {
        var sb = new StringBuilder();
        if (text[i] == '"')
        {
            i++;
            while (i < text.Length && text[i] != '"')
            {
                if (text[i] == '\\' && i + 1 < text.Length)
                {
                    i++;
                    sb.Append(text[i] switch { 'n' => '\n', 't' => '\t', _ => text[i] });
                }
                else sb.Append(text[i]);
                i++;
            }
            i++; // closing quote
        }
        else
        {
            while (i < text.Length && !char.IsWhiteSpace(text[i]) && text[i] is not '{' and not '}' and not '"') sb.Append(text[i++]);
        }
        return sb.ToString();
    }
}

public static class GameLibrary
{
    /// <summary>Library folders from libraryfolders.vdf (always including the Steam install folder).</summary>
    public static List<string> SteamLibraryFolders(string steamPath, string? libraryFoldersVdf)
    {
        var folders = new List<string> { steamPath };
        if (libraryFoldersVdf is not null)
        {
            var root = Vdf.Parse(libraryFoldersVdf).Child("libraryfolders");
            if (root is not null)
            {
                foreach (var lib in root.Children.Values)
                    if (lib["path"] is { Length: > 0 } p) folders.Add(p);
                // Old format: "1" "D:\\SteamLibrary" directly under libraryfolders.
                foreach (var (key, value) in root.Values)
                    if (int.TryParse(key, out _) && value.Contains('\\')) folders.Add(value);
            }
        }
        return folders.Select(f => f.Replace('/', '\\').TrimEnd('\\')).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>Tools and runtimes Steam installs alongside games.</summary>
    public static bool IsSteamTool(string appId, string name) =>
        appId is "228980" or "1070560" or "1391110" or "1628350" or "1493710" or "1826330"
        || name.Contains("Redistributable", StringComparison.OrdinalIgnoreCase)
        || name.StartsWith("Proton", StringComparison.OrdinalIgnoreCase)
        || name.StartsWith("Steam Linux Runtime", StringComparison.OrdinalIgnoreCase)
        || name.Contains("Steamworks", StringComparison.OrdinalIgnoreCase);

    /// <param name="coverFor">Resolves a cover image for an app id (file system lookup done by the caller).</param>
    public static GameEntry? FromSteamManifest(string acf, Func<string, string?> coverFor)
    {
        var app = Vdf.Parse(acf).Child("AppState");
        if (app?["appid"] is not { Length: > 0 } id || app["name"] is not { Length: > 0 } name) return null;
        if (IsSteamTool(id, name)) return null;
        DateTimeOffset? lastPlayed = long.TryParse(app["LastPlayed"], out var secs) && secs > 0 ? DateTimeOffset.FromUnixTimeSeconds(secs) : null;
        return new GameEntry("Steam", id, name, $"steam://rungameid/{id}", coverFor(id), null, lastPlayed);
    }

    /// <summary>Epic Games Launcher manifest (*.item, JSON).</summary>
    public static GameEntry? FromEpicManifest(string json)
    {
        JsonNode? m;
        try { m = JsonNode.Parse(json); }
        catch (JsonException) { return null; }
        string? S(string key) => m?[key] is JsonValue v && v.GetValueKind() == JsonValueKind.String ? v.GetValue<string>() : null;
        var name = S("DisplayName");
        var appName = S("AppName");
        var ns = S("CatalogNamespace");
        var item = S("CatalogItemId");
        if (name is null || appName is null || ns is null || item is null) return null;
        // Plugins/engine parts are not launchable games.
        if (m?["AppCategories"] is JsonArray cats && cats.Count > 0
            && !cats.Any(c => c is JsonValue cv && cv.GetValueKind() == JsonValueKind.String && cv.GetValue<string>().Equals("games", StringComparison.OrdinalIgnoreCase)))
            return null;
        var exe = S("InstallLocation") is { } loc && S("LaunchExecutable") is { } le ? Path.Combine(loc, le) : null;
        var launch = $"com.epicgames.launcher://apps/{Uri.EscapeDataString(ns)}%3A{Uri.EscapeDataString(item)}%3A{Uri.EscapeDataString(appName)}?action=launch&silent=true";
        return new GameEntry("Epic", appName, name, launch, null, exe, null);
    }

    public static List<GameEntry> Arrange(IEnumerable<GameEntry> games, GamesConfig config)
    {
        var distinct = games.GroupBy(g => (g.Store, g.Id)).Select(g => g.First());
        var sorted = config.Sort.Equals("name", StringComparison.OrdinalIgnoreCase)
            ? distinct.OrderBy(g => g.Name, StringComparer.CurrentCultureIgnoreCase)
            : distinct.OrderByDescending(g => g.LastPlayed ?? DateTimeOffset.MinValue).ThenBy(g => g.Name, StringComparer.CurrentCultureIgnoreCase);
        return config.Max > 0 ? sorted.Take(config.Max).ToList() : sorted.ToList();
    }
}
