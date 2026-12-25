using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Paddock.Widgets;

public sealed class BambuConfig
{
    /// <summary>Printer IP address or host name in the local network.</summary>
    public string Host { get; set; } = "";
    /// <summary>Serial number (printer screen → Settings → Device, or Bambu Studio → Device).</summary>
    public string Serial { get; set; } = "";
    /// <summary>LAN access code from the printer screen (encrypted in config.json).</summary>
    public string AccessCode { get; set; } = "";
    /// <summary>
    /// SHA-256 of the printer's certificate, remembered on the first connection ("trust on first use").
    /// The printer's certificate is self-signed, so this pin is what stops a machine in the network from
    /// posing as the printer and catching the access code. Empty = not pinned yet.
    /// </summary>
    public string CertFingerprint { get; set; } = "";
    public bool NotifyOnFinish { get; set; } = true;
}

public sealed record AmsTray(string Color, string? Material, bool Active);

public sealed record BambuStatus(
    string State,
    string StateLabel,
    int? Percent,
    int? RemainingMinutes,
    int? Layer,
    int? TotalLayers,
    string? JobName,
    double? Nozzle, double? NozzleTarget,
    double? Bed, double? BedTarget,
    double? Chamber,
    string? SpeedLabel,
    int? ErrorCode,
    IReadOnlyList<AmsTray> Trays)
{
    public bool IsPrinting => State is "RUNNING" or "PREPARE" or "PAUSE" or "SLICING";
    public bool IsFinished => State == "FINISH";
    public bool IsFailed => State == "FAILED" || ErrorCode is > 0;
}

/// <summary>
/// Bambu Lab printers report over local MQTT (TLS, port 8883, user "bblp", password = LAN access code) on
/// "device/&lt;serial&gt;/report". Many messages carry only changed fields, so they are merged into one state.
/// </summary>
public static class Bambu
{
    public static string ReportTopic(string serial) => $"device/{serial.Trim()}/report";
    public static string RequestTopic(string serial) => $"device/{serial.Trim()}/request";

    /// <summary>Asks the printer to send its complete state once (P1/A1 otherwise only send changes).</summary>
    public const string PushAll = """{"pushing":{"sequence_id":"0","command":"pushall","version":1,"push_target":1}}""";

    /// <summary>Merges a partial report into the accumulated state (objects recursively, arrays/values replaced).</summary>
    public static void Merge(JsonObject state, JsonObject patch)
    {
        foreach (var (key, value) in patch.ToList())
        {
            if (value is JsonObject patchObj && state[key] is JsonObject stateObj) Merge(stateObj, patchObj);
            else state[key] = value?.DeepClone();
        }
    }

    public static BambuStatus Read(JsonObject state)
    {
        var p = state["print"] as JsonObject ?? [];
        var gcodeState = Str(p["gcode_state"])?.ToUpperInvariant() ?? "UNKNOWN";
        int? error = Int(p["print_error"]) is { } e && e != 0 ? e : null;
        return new BambuStatus(
            gcodeState,
            StateLabel(gcodeState),
            Int(p["mc_percent"]),
            Int(p["mc_remaining_time"]),
            Int(p["layer_num"]),
            Int(p["total_layer_num"]),
            Str(p["subtask_name"]) is { Length: > 0 } job ? job : Str(p["gcode_file"]),
            Num(p["nozzle_temper"]), Num(p["nozzle_target_temper"]),
            Num(p["bed_temper"]), Num(p["bed_target_temper"]),
            Num(p["chamber_temper"]),
            Int(p["spd_lvl"]) switch { 1 => L.T("Leise", "Silent"), 2 => "Standard", 3 => "Sport", 4 => "Ludicrous", _ => null },
            error,
            Trays(p));
    }

    public static string StateLabel(string state) => state switch
    {
        "IDLE" => L.T("Bereit", "Ready"),
        "PREPARE" => L.T("Vorbereitung", "Preparing"),
        "SLICING" => L.T("Slicen", "Slicing"),
        "RUNNING" => L.T("Druckt", "Printing"),
        "PAUSE" => L.T("Pausiert", "Paused"),
        "FINISH" => L.T("Fertig", "Finished"),
        "FAILED" => L.T("Fehlgeschlagen", "Failed"),
        "UNKNOWN" => L.T("Unbekannt", "Unknown"),
        _ => state,
    };

    /// <summary>AMS slots (with the active one marked) plus the external spool when it holds filament.</summary>
    private static List<AmsTray> Trays(JsonObject print)
    {
        var trays = new List<AmsTray>();
        var ams = print["ams"] as JsonObject;
        var active = Str(ams?["tray_now"]);
        if (ams?["ams"] is JsonArray units)
        {
            foreach (var unit in units.OfType<JsonObject>())
            {
                var unitId = Int(unit["id"]) ?? 0;
                if (unit["tray"] is not JsonArray slots) continue;
                foreach (var slot in slots.OfType<JsonObject>())
                {
                    if (Str(slot["tray_color"]) is not { Length: >= 6 } color) continue; // empty slot
                    var slotId = Int(slot["id"]) ?? 0;
                    trays.Add(new AmsTray(ToArgb(color), Str(slot["tray_type"]), active == (unitId * 4 + slotId).ToString(CultureInfo.InvariantCulture)));
                }
            }
        }
        if (print["vt_tray"] is JsonObject external && Str(external["tray_color"]) is { Length: >= 6 } ext && Str(external["tray_type"]) is { Length: > 0 } type)
            trays.Add(new AmsTray(ToArgb(ext), type, active == "254"));
        return trays;
    }

    /// <summary>Bambu sends RRGGBBAA; WPF wants #AARRGGBB.</summary>
    public static string ToArgb(string rrggbbaa)
    {
        var hex = rrggbbaa.Trim().TrimStart('#');
        return hex.Length == 8 ? $"#{hex[6..8]}{hex[..6]}" : $"#FF{hex[..Math.Min(6, hex.Length)].PadRight(6, '0')}";
    }

    public static string FormatRemaining(int minutes) =>
        minutes >= 60 ? $"{minutes / 60}:{minutes % 60:00} h" : L.T($"{minutes} Min.", $"{minutes} min");

    private static string? Str(JsonNode? n) => n is JsonValue v ? v.GetValueKind() switch
    {
        JsonValueKind.String => v.GetValue<string>(),
        JsonValueKind.Number => v.ToJsonString(),
        _ => null,
    } : null;

    private static double? Num(JsonNode? n)
    {
        if (n is not JsonValue v) return null;
        if (v.GetValueKind() == JsonValueKind.Number && v.TryGetValue<double>(out var d)) return d;
        return v.GetValueKind() == JsonValueKind.String && double.TryParse(v.GetValue<string>(), NumberStyles.Float, CultureInfo.InvariantCulture, out d) ? d : null;
    }

    private static int? Int(JsonNode? n) => Num(n) is { } d ? (int)Math.Round(d) : null;
}
