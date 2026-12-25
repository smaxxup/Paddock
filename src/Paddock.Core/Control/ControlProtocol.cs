using System.Text.Json.Nodes;

namespace Paddock.Core.Control;

public sealed record PaddockState(string Id, string Title, string Kind, bool Collapsed, bool Visible);

/// <summary>A widget value for remote displays; Id = "&lt;paddock id&gt;/&lt;value key&gt;" stays stable across restarts.</summary>
public sealed record ValueState(string Id, string Paddock, string Label, string Text, string Level, double? Progress);

public sealed record ControlState(string Version, bool Hidden, string? Profile, IReadOnlyList<string> Profiles,
    IReadOnlyList<PaddockState> Paddocks, IReadOnlyList<ValueState> Values);

/// <summary>
/// Local remote control of a running Paddock (Stream Deck plugin, scripts, "Paddock.exe --toggle").
/// Transport: a named pipe only the current Windows user can open; one JSON object per line.
/// Request: {"id": 1, "cmd": "toggle"}. Answer: {"id": 1, "ok": true, ...} or {"id": 1, "ok": false, "error": "…"}.
/// After {"cmd": "subscribe"} the server also sends {"event": "state", "state": {…}} whenever something changes.
/// </summary>
public static class ControlProtocol
{
    public const int MaxLineLength = 64 * 1024;

    public static readonly IReadOnlyList<string> Commands = ["status", "subscribe", "toggle", "show", "hide", "search", "profile", "collapse"];

    /// <summary>Test aid: run a second, isolated Paddock (render test) with its own pipe.</summary>
    public const string PipeOverrideVariable = "PADDOCK_CONTROL_PIPE";

    /// <summary>Per user, so two people signed in on one PC each control their own Paddock.</summary>
    public static string PipeName(string userName) =>
        Environment.GetEnvironmentVariable(PipeOverrideVariable) is { Length: > 0 } custom ? custom
            : "Paddock-" + string.Concat(userName.Where(char.IsLetterOrDigit));

    /// <summary>
    /// Command-line form for a second start: --toggle, --show, --hide, --search, --profile "Name" (no name: all
    /// paddocks), --collapse "Title or id". Null if the arguments contain no command (normal start).
    /// </summary>
    public static JsonObject? FromCommandLine(IReadOnlyList<string> args)
    {
        for (var i = 0; i < args.Count; i++)
        {
            var arg = args[i].ToLowerInvariant();
            var next = i + 1 < args.Count && !args[i + 1].StartsWith("--", StringComparison.Ordinal) ? args[i + 1] : null;
            switch (arg)
            {
                case "--toggle" or "--show" or "--hide" or "--search":
                    return new JsonObject { ["cmd"] = arg[2..] };
                case "--profile":
                    return new JsonObject { ["cmd"] = "profile", ["name"] = next };
                case "--collapse" when next is not null:
                    return new JsonObject { ["cmd"] = "collapse", ["paddock"] = next };
            }
        }
        return null;
    }

    public static string? Validate(JsonObject request)
    {
        var cmd = Str(request, "cmd");
        if (cmd is null || !Commands.Contains(cmd)) return L.T($"Unbekannter Befehl \"{cmd}\". Möglich: {string.Join(", ", Commands)}.",
            $"Unknown command \"{cmd}\". Possible: {string.Join(", ", Commands)}.");
        if (cmd == "collapse" && string.IsNullOrWhiteSpace(Str(request, "paddock"))) return L.T("collapse braucht \"paddock\" (Titel oder Id).", "collapse needs \"paddock\" (title or id).");
        return null;
    }

    public static string? Str(JsonObject o, string name) =>
        o[name] is JsonValue v && v.TryGetValue<string>(out var s) ? s : null;

    /// <summary>The paddock a remote command means: exact id first, then title (case-insensitive).</summary>
    public static PaddockState? FindPaddock(IEnumerable<PaddockState> paddocks, string idOrTitle)
    {
        var list = paddocks.ToList();
        return list.FirstOrDefault(f => f.Id == idOrTitle)
               ?? list.FirstOrDefault(f => string.Equals(f.Title, idOrTitle.Trim(), StringComparison.CurrentCultureIgnoreCase));
    }

    public static JsonObject ToJson(ControlState s) => new()
    {
        ["version"] = s.Version,
        ["hidden"] = s.Hidden,
        ["profile"] = s.Profile,
        ["profiles"] = new JsonArray(s.Profiles.Select(p => (JsonNode)p).ToArray()),
        ["paddocks"] = new JsonArray(s.Paddocks.Select(f => (JsonNode)new JsonObject
        {
            ["id"] = f.Id, ["title"] = f.Title, ["kind"] = f.Kind, ["collapsed"] = f.Collapsed, ["visible"] = f.Visible,
        }).ToArray()),
        ["values"] = new JsonArray(s.Values.Select(v => (JsonNode)new JsonObject
        {
            ["id"] = v.Id, ["paddock"] = v.Paddock, ["label"] = v.Label, ["text"] = v.Text, ["level"] = v.Level, ["progress"] = v.Progress,
        }).ToArray()),
    };
}
