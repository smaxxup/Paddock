using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Paddock.Plugins;

namespace Paddock.Widgets;

public sealed class ScriptWidgetConfig
{
    /// <summary>Empty until the user chose something: a new widget must not run anything by itself.</summary>
    public string Command { get; set; } = "";
    public string Arguments { get; set; } = "";
    public int IntervalSeconds { get; set; } = 60;
    public int TimeoutSeconds { get; set; } = 20;
}

/// <summary>One line printed by a script.</summary>
/// <param name="Progress">0..1 for a bar below the line, else null.</param>
public sealed record ScriptRow(string Label, string Value, WidgetLevel Level, string? Detail = null, double? Progress = null);

public static class ScriptOutput
{
    private const int MaxText = 2000, MaxRows = 100;

    /// <summary>
    /// Parses a script's stdout: {"items":[{"label","value","state","detail","progress"}]} or {"text":"…"}.
    /// Anything else is shown as plain text so a broken script is still visible instead of silent.
    /// </summary>
    public static (IReadOnlyList<ScriptRow> Rows, string? Text) Parse(string stdout)
    {
        var trimmed = stdout.Trim().TrimStart('\uFEFF');
        if (trimmed.Length == 0) return ([], L.T("(keine Ausgabe)", "(no output)"));
        try
        {
            if (JsonNode.Parse(trimmed) is JsonObject root)
            {
                var text = Str(root["text"]) is { } t ? Shorten(t) : null;
                if (root["items"] is JsonArray items) return (items.OfType<JsonObject>().Take(MaxRows).Select(Row).ToList(), text);
                // ConvertTo-Json of Windows PowerShell can turn a list with one entry into the entry itself.
                if (root["items"] is JsonObject single) return ([Row(single)], text);
                if (text is not null) return ([], text);
            }
        }
        catch (Exception ex) when (ex is JsonException or ArgumentException) { } // ArgumentException: the same name twice
        return ([], Shorten(trimmed));
    }

    private static ScriptRow Row(JsonObject o) => new(
        Str(o["label"]) ?? "",
        Str(o["value"]) ?? "",
        ParseLevel(Str(o["state"])),
        Str(o["detail"]),
        double.TryParse(Str(o["progress"]), NumberStyles.Float, CultureInfo.InvariantCulture, out var p) && double.IsFinite(p) ? Math.Clamp(p, 0, 1) : null);

    private static string Shorten(string text) => text.Length > MaxText ? text[..MaxText] + " …" : text;

    private static string? Str(JsonNode? node) => node switch
    {
        null => null,
        JsonValue v when v.GetValueKind() == JsonValueKind.String => v.GetValue<string>(),
        _ => node.ToJsonString(),
    };

    public static WidgetLevel ParseLevel(string? state) => state?.Trim().ToLowerInvariant() switch
    {
        "ok" or "up" or "good" or "green" => WidgetLevel.Ok,
        "warn" or "warning" or "slow" or "yellow" => WidgetLevel.Warning,
        "crit" or "critical" or "error" or "down" or "red" => WidgetLevel.Critical,
        _ => WidgetLevel.None,
    };

    /// <summary>For Stream Deck keys: the label identifies a line; a repeated label gets a number.</summary>
    public static IReadOnlyList<WidgetValue> Values(IReadOnlyList<ScriptRow> rows, string? text)
    {
        if (rows.Count == 0) return text is null ? [] : [new WidgetValue("text", "Text", text.Split('\n')[0].Trim())];
        var seen = new Dictionary<string, int>();
        return rows.Select(r =>
        {
            var number = seen[r.Label] = seen.GetValueOrDefault(r.Label) + 1;
            return new WidgetValue(number == 1 ? r.Label : $"{r.Label}#{number}", r.Label, r.Value, r.Level, r.Progress);
        }).ToList();
    }

    /// <summary>
    /// UTF-8 if it is valid UTF-8. Otherwise the code page of the Windows console, in which Windows PowerShell and cmd
    /// write umlauts.
    /// </summary>
    public static string Decode(byte[] bytes)
    {
        try { return new UTF8Encoding(false, throwOnInvalidBytes: true).GetString(bytes); }
        catch (DecoderFallbackException)
        {
            var oem = CodePagesEncodingProvider.Instance.GetEncoding(CultureInfo.CurrentCulture.TextInfo.OEMCodePage);
            return (oem ?? Encoding.Latin1).GetString(bytes);
        }
    }

    /// <summary>How to run a chosen file, by its extension.</summary>
    public static (string Command, string Arguments) CommandFor(string file) => Path.GetExtension(file).ToLowerInvariant() switch
    {
        ".ps1" => ("powershell", $"-NoProfile -ExecutionPolicy Bypass -File \"{file}\""),
        ".py" => ("python", $"\"{file}\""),
        ".js" or ".mjs" => ("node", $"\"{file}\""),
        ".bat" or ".cmd" => ("cmd", $"/d /c \"\"{file}\"\""),
        _ => (file, ""),
    };
}
