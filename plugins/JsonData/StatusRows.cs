using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Paddock.Widgets;

public enum StatusLevel { None, Ok, Warning, Critical }

/// <summary>One line of a status widget (data/script widgets).</summary>
public sealed record StatusRow(string Label, string Value, StatusLevel Level, string? Detail = null, double? Number = null);

// --- data widget (JSON API) ---------------------------------------------------------------------------------

public sealed class DataWidgetConfig
{
    public string Url { get; set; } = "";

    /// <summary>Encrypted secret; insert it into headers or the URL with {secret}.</summary>
    public string Secret { get; set; } = "";
    public Dictionary<string, string> Headers { get; set; } = [];
    public int IntervalSeconds { get; set; } = 60;

    /// <summary>Accept a self-signed HTTPS certificate (Proxmox, NAS, …): the first one seen is pinned.</summary>
    public bool AllowSelfSigned { get; set; }

    /// <summary>SHA-256 of the pinned self-signed certificate; filled on first contact.</summary>
    public string CertFingerprint { get; set; } = "";
    public List<DataItemConfig> Items { get; set; } = [];
}

public sealed class DataItemConfig
{
    public string Label { get; set; } = "";
    public string Path { get; set; } = "$";
    /// <summary>.NET format for numbers, e.g. "{0:0.0}", or "bytes" / "duration" (seconds); strings are shown as they are.</summary>
    public string? Format { get; set; }
    public string? Unit { get; set; }
    public double? WarnAbove { get; set; }
    public double? CritAbove { get; set; }
    public double? WarnBelow { get; set; }
    public double? CritBelow { get; set; }
    public bool Sparkline { get; set; }

    /// <summary>Replaces raw values with text, e.g. {"1": "online", "0": "offline"}. Thresholds still use the raw number.</summary>
    public Dictionary<string, string>? Map { get; set; }
}

/// <summary>A JSON value found in a response, offered in the settings dialog.</summary>
public sealed record JsonLeaf(string Path, string Preview, bool IsNumber);

/// <summary>Starting point for a known service: address pattern, header and what to pick.</summary>
public sealed record DataWidgetTemplate(string Name, string Url, IReadOnlyDictionary<string, string> Headers, bool AllowSelfSigned, string Hint)
{
    public static IReadOnlyList<DataWidgetTemplate> All =>
    [
        new(L.T("Eigene API", "Your own API"), "https://", new Dictionary<string, string>(), false,
            L.T("Adresse einer beliebigen JSON-Schnittstelle. Zugangsdaten als Geheimnis eintragen und mit {secret} in Adresse oder Header einsetzen.",
                "Address of any JSON API. Enter credentials as the secret and insert them into address or headers with {secret}.")),
        new(L.T("Proxmox VE (Knoten)", "Proxmox VE (node)"), "https://proxmox:8006/api2/json/nodes/pve/status",
            new Dictionary<string, string> { ["Authorization"] = "PVEAPIToken={secret}" }, true,
            L.T(
                "„proxmox“ und den Knotennamen „pve“ anpassen. Geheimnis: API-Token im Format benutzer@pam!tokenname=uuid " +
                "(Rechenzentrum → Berechtigungen → API-Token; Rolle PVEAuditor genügt). CPU: data.cpu mit Format {0:P0}, RAM: data.memory.used mit Format bytes.",
                "Adjust “proxmox” and the node name “pve”. Secret: API token in the format user@pam!tokenname=uuid " +
                "(Datacenter → Permissions → API Tokens; role PVEAuditor is enough). CPU: data.cpu with format {0:P0}, RAM: data.memory.used with format bytes.")),
        new(L.T("Uptime Kuma (Statusseite)", "Uptime Kuma (status page)"), "http://uptime-kuma:3001/api/status-page/heartbeat/SLUG",
            new Dictionary<string, string>(), false,
            L.T(
                "SLUG = Kurzname deiner Statusseite. Status: heartbeatList.<id>[-1].status (1 = online, 0 = offline), " +
                "Verfügbarkeit: uptimeList.<id>_24 mit Format {0:P1}.",
                "SLUG = short name of your status page. Status: heartbeatList.<id>[-1].status (1 = online, 0 = offline), " +
                "uptime: uptimeList.<id>_24 with format {0:P1}.")),
        new("Glances", "http://server:61208/api/4/quicklook", new Dictionary<string, string>(), false,
            L.T("Glances im Webserver-Modus (glances -w). Werte: cpu, mem, swap, load. Andere Bereiche: /api/4/fs, /api/4/sensors.",
                "Glances in web server mode (glances -w). Values: cpu, mem, swap, load. Other sections: /api/4/fs, /api/4/sensors.")),
        new("Pi-hole v5", "http://pi.hole/admin/api.php?summaryRaw&auth={secret}", new Dictionary<string, string>(), false,
            L.T(
                "Geheimnis: API-Token (Einstellungen → API → Show API token). Werte: dns_queries_today, ads_blocked_today, ads_percentage_today. " +
                "Pi-hole v6: Adresse http://pi.hole/api/stats/summary – geht nur ohne Web-Passwort, mit Passwort braucht v6 eine Anmeldesitzung.",
                "Secret: API token (Settings → API → Show API token). Values: dns_queries_today, ads_blocked_today, ads_percentage_today. " +
                "Pi-hole v6: address http://pi.hole/api/stats/summary – only works without a web password; with one, v6 needs a login session.")),
    ];
}

public static class DataWidget
{
    public const string SecretPlaceholder = "{secret}";

    public static StatusRow Evaluate(JsonNode? root, DataItemConfig item)
    {
        var node = JsonPath.Select(root, item.Path);
        if (node is null) return new StatusRow(item.Label, "–", StatusLevel.Warning, L.T($"{item.Path} nicht gefunden", $"{item.Path} not found"));

        double? number = null;
        string text, raw;
        if (node is JsonValue v && v.GetValueKind() == JsonValueKind.Number && v.TryGetValue<double>(out var d))
        {
            number = d;
            raw = d.ToString(CultureInfo.InvariantCulture);
            text = FormatNumber(d, item.Format);
        }
        else if (node is JsonValue s && s.GetValueKind() == JsonValueKind.String)
        {
            text = raw = s.GetValue<string>();
            if (double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed))
            {
                number = parsed;
                if (!string.IsNullOrEmpty(item.Format)) text = FormatNumber(parsed, item.Format);
            }
        }
        else if (node is JsonValue b && b.GetValueKind() is JsonValueKind.True or JsonValueKind.False)
        {
            raw = b.GetValue<bool>() ? "true" : "false";
            text = b.GetValue<bool>() ? L.T("ja", "yes") : L.T("nein", "no");
        }
        else
            text = raw = node.ToJsonString();

        if (item.Map is { Count: > 0 } map && map.TryGetValue(raw, out var mapped)) text = mapped;
        else if (!string.IsNullOrEmpty(item.Unit)) text += " " + item.Unit;
        return new StatusRow(item.Label, text, Level(number, item), null, number);
    }

    public static StatusLevel Level(double? value, DataItemConfig item)
    {
        if (value is not { } v) return StatusLevel.None;
        if (v > item.CritAbove || v < item.CritBelow) return StatusLevel.Critical;
        if (v > item.WarnAbove || v < item.WarnBelow) return StatusLevel.Warning;
        var hasThresholds = item.WarnAbove ?? item.CritAbove ?? item.WarnBelow ?? item.CritBelow;
        return hasThresholds is null ? StatusLevel.None : StatusLevel.Ok;
    }

    public static string FormatNumber(double value, string? format) => format?.Trim().ToLowerInvariant() switch
    {
        null or "" => value.ToString("0.##", CultureInfo.CurrentCulture),
        "bytes" => FormatBytes(value),
        "duration" => FormatDuration(value),
        _ => SafeFormat(format, value),
    };

    public static string FormatBytes(double bytes)
    {
        string[] units = ["B", "KB", "MB", "GB", "TB", "PB"];
        var i = 0;
        while (Math.Abs(bytes) >= 1024 && i < units.Length - 1) { bytes /= 1024; i++; }
        return bytes.ToString(i == 0 || Math.Abs(bytes) >= 100 ? "0" : "0.#", CultureInfo.CurrentCulture) + " " + units[i];
    }

    /// <summary>Seconds as the two largest units, e.g. "3 T 4 Std", "12 Min".</summary>
    public static string FormatDuration(double seconds)
    {
        var t = TimeSpan.FromSeconds(Math.Clamp(seconds, 0, TimeSpan.MaxValue.TotalSeconds / 2));
        if (t.TotalDays >= 1) return L.T($"{(int)t.TotalDays} T {t.Hours} Std", $"{(int)t.TotalDays} d {t.Hours} h");
        if (t.TotalHours >= 1) return L.T($"{t.Hours} Std {t.Minutes} Min", $"{t.Hours} h {t.Minutes} min");
        if (t.TotalMinutes >= 1) return L.T($"{t.Minutes} Min", $"{t.Minutes} min");
        return $"{t.Seconds} s";
    }

    private static string SafeFormat(string format, double value)
    {
        try { return string.Format(CultureInfo.CurrentCulture, format, value); }
        catch (FormatException) { return value.ToString(CultureInfo.CurrentCulture); }
    }

    /// <summary>The request address with the secret inserted (URL-encoded); null unless http(s).</summary>
    public static Uri? RequestUri(DataWidgetConfig config, string? secret)
    {
        var url = config.Url.Trim().Replace(SecretPlaceholder, Uri.EscapeDataString(secret ?? ""), StringComparison.OrdinalIgnoreCase);
        return Uri.TryCreate(url, UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps) ? uri : null;
    }

    public static IEnumerable<KeyValuePair<string, string>> RequestHeaders(DataWidgetConfig config, string? secret) =>
        config.Headers
            .Where(h => !string.IsNullOrWhiteSpace(h.Key))
            .Select(h => KeyValuePair.Create(h.Key.Trim(), h.Value.Replace(SecretPlaceholder, secret ?? "", StringComparison.OrdinalIgnoreCase)));

    /// <summary>True if the request carries the secret, headers (which usually hold API keys) or user info in the address.</summary>
    public static bool SendsCredentials(DataWidgetConfig config) =>
        config.Headers.Any(h => !string.IsNullOrWhiteSpace(h.Key))
        || config.Url.Contains(SecretPlaceholder, StringComparison.OrdinalIgnoreCase)
        || (Uri.TryCreate(config.Url, UriKind.Absolute, out var uri) && uri.UserInfo.Length > 0);

    /// <summary>All values in a response with their path, for picking in the settings dialog. Arrays list their first and last entries.</summary>
    public static List<JsonLeaf> Leaves(JsonNode? root, int max = 2000, int arrayItems = 5)
    {
        var result = new List<JsonLeaf>();
        void Walk(JsonNode? node, string path)
        {
            if (result.Count >= max) return;
            switch (node)
            {
                case JsonObject obj:
                    foreach (var (name, child) in obj)
                        if (Segment(name) is { } segment) Walk(child, path + segment);
                    break;
                case JsonArray arr:
                    for (var i = 0; i < Math.Min(arr.Count, arrayItems); i++) Walk(arr[i], $"{path}[{i}]");
                    if (arr.Count > arrayItems) Walk(arr[^1], $"{path}[-1]"); // newest entry of histories
                    break;
                case JsonValue value:
                    var kind = value.GetValueKind();
                    var preview = kind == JsonValueKind.String ? value.GetValue<string>() : value.ToJsonString();
                    if (preview.Length > 80) preview = preview[..80] + " …";
                    result.Add(new JsonLeaf(path, preview, kind == JsonValueKind.Number));
                    break;
                default:
                    result.Add(new JsonLeaf(path, "null", false));
                    break;
            }
        }
        Walk(root, "$");
        return result;
    }

    /// <summary>Path segment for a property name; null if <see cref="JsonPath"/> cannot address it.</summary>
    private static string? Segment(string name) =>
        name.Length > 0 && name.All(c => char.IsLetterOrDigit(c) || c is '_' or '-') ? "." + name
        : name.Contains(']') ? null
        : !name.Contains('\'') ? $"['{name}']"
        : !name.Contains('"') ? $"[\"{name}\"]"
        : null;

    // --- text forms used by the settings dialog -------------------------------------------------------------

    /// <summary>"&gt; 80" (above, also without operator) or "&lt; 1" (below); empty = off. False if not understood.</summary>
    public static bool TryParseThreshold(string text, out double? above, out double? below)
    {
        above = below = null;
        var t = text.Trim();
        if (t.Length == 0) return true;
        var isBelow = t[0] == '<';
        if (t[0] is '<' or '>') t = t[1..].Trim();
        if (!double.TryParse(t.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var value)) return false;
        if (isBelow) below = value; else above = value;
        return true;
    }

    public static string FormatThreshold(double? above, double? below) =>
        above is { } a ? "> " + a.ToString(CultureInfo.InvariantCulture)
        : below is { } b ? "< " + b.ToString(CultureInfo.InvariantCulture) : "";

    /// <summary>"1=online, 0=offline" → map; entries without "=" are ignored.</summary>
    public static Dictionary<string, string>? ParseMap(string text)
    {
        var map = text.Split([',', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(p => p.Split('=', 2, StringSplitOptions.TrimEntries))
            .Where(p => p.Length == 2 && p[0].Length > 0)
            .GroupBy(p => p[0]).ToDictionary(g => g.Key, g => g.Last()[1]);
        return map.Count == 0 ? null : map;
    }

    public static string FormatMap(Dictionary<string, string>? map) =>
        map is null ? "" : string.Join(", ", map.Select(e => $"{e.Key}={e.Value}"));

    /// <summary>One header per line, "Name: Wert".</summary>
    public static Dictionary<string, string> ParseHeaders(string text) =>
        text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(l => l.Split(':', 2, StringSplitOptions.TrimEntries))
            .Where(p => p.Length == 2 && p[0].Length > 0)
            .GroupBy(p => p[0], StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.Last()[1]);

    public static string FormatHeaders(Dictionary<string, string> headers) =>
        string.Join(Environment.NewLine, headers.Select(h => $"{h.Key}: {h.Value}"));

    /// <summary>A readable label from a path: "$.data.memory.used" → "memory used".</summary>
    public static string LabelFor(string path)
    {
        var names = Regex.Matches(path, @"(?<=\.)[^.\[]+|(?<=\[')[^']+")
            .Select(m => m.Value).Where(n => n is not "data" and not "result").ToList();
        return names.Count == 0 ? L.T("Wert", "Value") : string.Join(" ", names.TakeLast(2)).Replace('_', ' ');
    }
}

// <summary>Small JSONPath subset: $, .name, ['name with space'], ["name"], [3], [-1] (from the end).</summary>
public static class JsonPath
{
    public static JsonNode? Select(JsonNode? root, string path)
    {
        var node = root;
        var p = path.Trim();
        var i = 0;
        if (p.StartsWith('$')) i = 1;
        while (i < p.Length && node is not null)
        {
            if (p[i] == '.')
            {
                var start = ++i;
                while (i < p.Length && p[i] is not '.' and not '[') i++;
                node = Child(node, p[start..i]);
            }
            else if (p[i] == '[')
            {
                var close = p.IndexOf(']', i);
                if (close < 0) return null;
                var inner = p[(i + 1)..close].Trim();
                i = close + 1;
                if (inner.Length >= 2 && inner[0] is '\'' or '"' && inner[^1] == inner[0])
                    node = Child(node, inner[1..^1]);
                else if (int.TryParse(inner, out var idx) && node is JsonArray arr)
                    node = idx >= 0 ? (idx < arr.Count ? arr[idx] : null) : (arr.Count + idx >= 0 ? arr[arr.Count + idx] : null);
                else return null;
            }
            else
            {
                // Path without leading "$." – treat the first segment as a property name.
                var start = i;
                while (i < p.Length && p[i] is not '.' and not '[') i++;
                node = Child(node, p[start..i]);
            }
        }
        return node;
    }

    private static JsonNode? Child(JsonNode node, string name) =>
        node is JsonObject obj && obj.TryGetPropertyValue(name, out var child) ? child : null;
}

// --- script widget ---------------------------------------------------------------------------------------

public sealed class ScriptWidgetConfig
{
    public string Command { get; set; } = "powershell";
    public string Arguments { get; set; } = "-NoProfile -ExecutionPolicy Bypass -File \"C:\\scripts\\status.ps1\"";
    public int IntervalSeconds { get; set; } = 60;
    public int TimeoutSeconds { get; set; } = 20;
}

public static class ScriptOutput
{
    /// <summary>
    /// Parses a script's stdout: {"items":[{"label","value","state","detail"}]} or {"text":"…"}.
    /// Anything else is shown as plain text so a broken script is still visible instead of silent.
    /// </summary>
    public static (IReadOnlyList<StatusRow> Rows, string? Text) Parse(string stdout)
    {
        var trimmed = stdout.Trim();
        if (trimmed.Length == 0) return ([], L.T("(keine Ausgabe)", "(no output)"));
        try
        {
            var root = JsonNode.Parse(trimmed);
            if (root?["items"] is JsonArray items)
            {
                var rows = items.OfType<JsonObject>().Select(o => new StatusRow(
                    Str(o["label"]) ?? "",
                    Str(o["value"]) ?? "",
                    ParseLevel(Str(o["state"])),
                    Str(o["detail"]),
                    o["value"] is JsonValue jv && jv.TryGetValue<double>(out var n) ? n : null)).ToList();
                return (rows, Str(root["text"]));
            }
            if (Str(root?["text"]) is { } text) return ([], text);
        }
        catch (JsonException) { }
        return ([], trimmed.Length > 2000 ? trimmed[..2000] + " …" : trimmed);
    }

    private static string? Str(JsonNode? node) => node switch
    {
        null => null,
        JsonValue v when v.GetValueKind() == JsonValueKind.String => v.GetValue<string>(),
        _ => node.ToJsonString(),
    };

    public static StatusLevel ParseLevel(string? state) => state?.Trim().ToLowerInvariant() switch
    {
        "ok" or "up" or "good" or "green" => StatusLevel.Ok,
        "warn" or "warning" or "slow" or "yellow" => StatusLevel.Warning,
        "crit" or "critical" or "error" or "down" or "red" => StatusLevel.Critical,
        _ => StatusLevel.None,
    };
}
