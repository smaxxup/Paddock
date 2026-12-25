using System.Globalization;
using System.Text.Json.Nodes;

namespace Paddock.Widgets;

public sealed class HomeAssistantConfig
{
    /// <summary>Address of Home Assistant, e.g. "http://homeassistant.local:8123" or "https://ha.example.com".</summary>
    public string Url { get; set; } = "http://homeassistant.local:8123";
    /// <summary>Long-lived access token (profile → Security). Encrypted in config.json.</summary>
    public string Token { get; set; } = "";
    /// <summary>Entity ids in display order.</summary>
    public List<string> Entities { get; set; } = [];
    /// <summary>Group the rows by Home Assistant area (living room, office, …).</summary>
    public bool GroupByArea { get; set; } = true;
}

/// <summary>One entity as Home Assistant reports it.</summary>
public sealed record HaEntity(string EntityId, string State, JsonObject Attributes)
{
    public string Domain => EntityId.IndexOf('.') is > 0 and var i ? EntityId[..i] : EntityId;
    public string Name => HomeAssistant.Str(Attributes["friendly_name"]) is { Length: > 0 } n ? n : EntityId;
    public string? Unit => HomeAssistant.Str(Attributes["unit_of_measurement"]);
    public string? DeviceClass => HomeAssistant.Str(Attributes["device_class"]);
    public bool IsUnavailable => State is "unavailable" or "unknown";
}

/// <summary>What a click on an entity row does.</summary>
public enum HaControl
{
    /// <summary>Display only.</summary>
    None,
    /// <summary>On/off (lights, switches, …).</summary>
    Toggle,
    /// <summary>Run once (scenes, scripts, buttons).</summary>
    Press,
}

/// <summary>Area (room) information from Home Assistant's registries.</summary>
public sealed record HaAreas(IReadOnlyDictionary<string, string> AreaOfEntity, IReadOnlySet<string> Internal)
{
    public static readonly HaAreas Empty = new(new Dictionary<string, string>(), new HashSet<string>());
    public string? AreaOf(string entityId) => AreaOfEntity.GetValueOrDefault(entityId);
}

/// <summary>Home Assistant WebSocket API: messages, state updates and display rules.</summary>
public static class HomeAssistant
{
    // --- connection ---------------------------------------------------------------------------------------

    /// <summary>
    /// WebSocket endpoint for the configured address. Only scheme, host and port are used, so a copied dashboard
    /// URL ("…/lovelace/0") works too.
    /// </summary>
    public static Uri WebSocketUri(string baseUrl)
    {
        var text = baseUrl.Trim();
        if (!text.Contains("://")) text = "http://" + text;
        var site = new Uri(text);
        var scheme = site.Scheme switch
        {
            "https" or "wss" => "wss",
            "http" or "ws" => "ws",
            _ => throw new UriFormatException(L.T($"Adresse muss mit http:// oder https:// beginnen: {baseUrl}", $"The address must start with http:// or https://: {baseUrl}")),
        };
        return new UriBuilder(scheme, site.Host, site.Port, "/api/websocket").Uri;
    }

    public static string AuthMessage(string token) =>
        new JsonObject { ["type"] = "auth", ["access_token"] = token }.ToJsonString();

    public static string Command(int id, string type, JsonObject? fields = null)
    {
        var message = new JsonObject { ["id"] = id, ["type"] = type };
        if (fields is not null)
            foreach (var (key, value) in fields) message[key] = value?.DeepClone();
        return message.ToJsonString();
    }

    public static JsonObject SubscribeEntitiesFields(IEnumerable<string> entityIds) =>
        new() { ["entity_ids"] = new JsonArray(entityIds.Select(id => (JsonNode)id).ToArray()) };

    public static JsonObject CallServiceFields(string domain, string service, string entityId, JsonObject? data = null)
    {
        var fields = new JsonObject
        {
            ["domain"] = domain,
            ["service"] = service,
            ["target"] = new JsonObject { ["entity_id"] = entityId },
        };
        if (data is not null) fields["service_data"] = data;
        return fields;
    }

    // --- states -------------------------------------------------------------------------------------------

    /// <summary>Result of "get_states".</summary>
    public static List<HaEntity> ParseStates(JsonNode? result) =>
        result is JsonArray list
            ? list.OfType<JsonObject>()
                .Where(o => Str(o["entity_id"]) is { Length: > 0 })
                .Select(o => new HaEntity(Str(o["entity_id"])!, Str(o["state"]) ?? "", o["attributes"]?.DeepClone() as JsonObject ?? []))
                .ToList()
            : [];

    /// <summary>
    /// Applies a "subscribe_entities" event: "a" = added (full state), "c" = changed ("+" new values,
    /// "-" removed attributes), "r" = removed. States use the compressed keys "s" (state) and "a" (attributes).
    /// </summary>
    public static void ApplyEntityEvent(IDictionary<string, HaEntity> states, JsonObject ev)
    {
        if (ev["a"] is JsonObject added)
        {
            foreach (var (id, node) in added)
                if (node is JsonObject s) states[id] = new HaEntity(id, Str(s["s"]) ?? "", s["a"]?.DeepClone() as JsonObject ?? []);
        }
        if (ev["c"] is JsonObject changed)
        {
            foreach (var (id, node) in changed)
            {
                if (node is not JsonObject diff || !states.TryGetValue(id, out var current)) continue;
                var state = current.State;
                var attributes = (JsonObject)current.Attributes.DeepClone();
                if (diff["+"] is JsonObject plus)
                {
                    if (Str(plus["s"]) is { } s) state = s;
                    if (plus["a"] is JsonObject newAttributes)
                        foreach (var (key, value) in newAttributes) attributes[key] = value?.DeepClone();
                }
                if (diff["-"] is JsonObject minus && minus["a"] is JsonArray gone)
                    foreach (var key in gone.Select(Str).OfType<string>()) attributes.Remove(key);
                states[id] = new HaEntity(id, state, attributes);
            }
        }
        if (ev["r"] is JsonArray removed)
            foreach (var id in removed.Select(Str).OfType<string>()) states.Remove(id);
    }

    /// <summary>
    /// Areas from "config/area_registry/list", "config/device_registry/list" and "config/entity_registry/list".
    /// An entity's own area wins over its device's. Internal = configuration/diagnostic, hidden or disabled entities.
    /// </summary>
    public static HaAreas ParseAreas(JsonNode? areas, JsonNode? devices, JsonNode? entities)
    {
        var areaNames = (areas as JsonArray ?? []).OfType<JsonObject>()
            .Where(a => Str(a["area_id"]) is not null && Str(a["name"]) is not null)
            .ToDictionary(a => Str(a["area_id"])!, a => Str(a["name"])!);
        var deviceArea = (devices as JsonArray ?? []).OfType<JsonObject>()
            .Where(d => Str(d["id"]) is not null && Str(d["area_id"]) is not null)
            .ToDictionary(d => Str(d["id"])!, d => Str(d["area_id"])!);

        var result = new Dictionary<string, string>();
        var hidden = new HashSet<string>();
        foreach (var e in (entities as JsonArray ?? []).OfType<JsonObject>())
        {
            if (Str(e["entity_id"]) is not { } id) continue;
            var areaId = Str(e["area_id"]) ?? (Str(e["device_id"]) is { } device ? deviceArea.GetValueOrDefault(device) : null);
            if (areaId is not null && areaNames.TryGetValue(areaId, out var name)) result[id] = name;
            if (Str(e["entity_category"]) is not null || Str(e["hidden_by"]) is not null || Str(e["disabled_by"]) is not null) hidden.Add(id);
        }
        return new HaAreas(result, hidden);
    }

    // --- controls -----------------------------------------------------------------------------------------

    /// <summary>
    /// Which entities can be operated with a click. Locks, alarm panels and garage doors/gates stay display-only on
    /// purpose: a misclick on the desktop must never open the front door.
    /// </summary>
    public static HaControl ControlFor(HaEntity e) => e.Domain switch
    {
        "light" or "switch" or "input_boolean" or "fan" or "humidifier" or "automation" => HaControl.Toggle,
        "cover" => e.DeviceClass is "garage" or "gate" or "door" ? HaControl.None : HaControl.Toggle,
        "scene" or "script" or "button" or "input_button" => HaControl.Press,
        _ => HaControl.None,
    };

    /// <summary>Service that a click calls, e.g. ("light", "toggle") or ("button", "press").</summary>
    public static (string Domain, string Service)? ServiceFor(HaEntity e) => ControlFor(e) switch
    {
        HaControl.Toggle => (e.Domain, "toggle"),
        HaControl.Press => (e.Domain, e.Domain is "button" or "input_button" ? "press" : "turn_on"),
        _ => null,
    };

    public static bool IsOn(HaEntity e) => e.State is "on" or "open" or "opening";

    public static bool SupportsBrightness(HaEntity e) =>
        e.Domain == "light" && (e.Attributes["brightness"] is not null
                                || (e.Attributes["supported_color_modes"] is JsonArray modes && modes.Select(Str).Any(m => m is not null and not "onoff")));

    /// <summary>Brightness in percent (Home Assistant uses 0–255), null while off.</summary>
    public static int? BrightnessPercent(HaEntity e) =>
        e.Attributes["brightness"] is JsonValue v && v.TryGetValue<double>(out var b) ? (int)Math.Round(b * 100 / 255) : null;

    // --- display ------------------------------------------------------------------------------------------

    private static readonly Dictionary<string, (string On, string Off)> GermanBinaryLabels = new()
    {
        ["door"] = ("Offen", "Geschlossen"), ["window"] = ("Offen", "Geschlossen"), ["opening"] = ("Offen", "Geschlossen"),
        ["garage_door"] = ("Offen", "Geschlossen"),
        ["motion"] = ("Bewegung", "Ruhe"), ["occupancy"] = ("Belegt", "Frei"), ["presence"] = ("Anwesend", "Abwesend"),
        ["moisture"] = ("Nass", "Trocken"), ["battery"] = ("Niedrig", "Normal"), ["battery_charging"] = ("Lädt", "Lädt nicht"),
        ["connectivity"] = ("Verbunden", "Getrennt"), ["lock"] = ("Entriegelt", "Verriegelt"),
        ["smoke"] = ("Rauch!", "OK"), ["gas"] = ("Gas!", "OK"), ["carbon_monoxide"] = ("CO!", "OK"),
        ["problem"] = ("Problem", "OK"), ["safety"] = ("Unsicher", "Sicher"), ["tamper"] = ("Manipulation", "OK"),
        ["running"] = ("Läuft", "Aus"), ["plug"] = ("Eingesteckt", "Ausgesteckt"), ["power"] = ("Strom", "Kein Strom"),
        ["update"] = ("Update verfügbar", "Aktuell"),
    };

    private static readonly Dictionary<string, string> GermanStateLabels = new()
    {
        ["on"] = "An", ["off"] = "Aus", ["open"] = "Offen", ["closed"] = "Geschlossen", ["opening"] = "Öffnet …",
        ["closing"] = "Schließt …", ["locked"] = "Verriegelt", ["unlocked"] = "Entriegelt", ["locking"] = "Verriegelt …",
        ["unlocking"] = "Entriegelt …", ["jammed"] = "Blockiert", ["home"] = "Zuhause", ["not_home"] = "Unterwegs",
        ["playing"] = "Spielt", ["paused"] = "Pausiert", ["idle"] = "Bereit", ["standby"] = "Standby",
        ["unavailable"] = "nicht verfügbar", ["unknown"] = "unbekannt",
        ["armed_home"] = "Scharf (zuhause)", ["armed_away"] = "Scharf (abwesend)", ["armed_night"] = "Scharf (Nacht)",
        ["disarmed"] = "Unscharf", ["triggered"] = "Alarm!", ["arming"] = "Wird scharf …", ["pending"] = "Verzögerung …",
        ["heat"] = "Heizen", ["cool"] = "Kühlen", ["heat_cool"] = "Heizen/Kühlen", ["auto"] = "Automatik", ["dry"] = "Entfeuchten",
        ["fan_only"] = "Lüften", ["above_horizon"] = "Über dem Horizont", ["below_horizon"] = "Unter dem Horizont",
    };

    // The words Home Assistant's own English interface uses.
    private static readonly Dictionary<string, (string On, string Off)> EnglishBinaryLabels = new()
    {
        ["door"] = ("Open", "Closed"), ["window"] = ("Open", "Closed"), ["opening"] = ("Open", "Closed"),
        ["garage_door"] = ("Open", "Closed"),
        ["motion"] = ("Detected", "Clear"), ["occupancy"] = ("Occupied", "Clear"), ["presence"] = ("Home", "Away"),
        ["moisture"] = ("Wet", "Dry"), ["battery"] = ("Low", "Normal"), ["battery_charging"] = ("Charging", "Not charging"),
        ["connectivity"] = ("Connected", "Disconnected"), ["lock"] = ("Unlocked", "Locked"),
        ["smoke"] = ("Smoke!", "OK"), ["gas"] = ("Gas!", "OK"), ["carbon_monoxide"] = ("CO!", "OK"),
        ["problem"] = ("Problem", "OK"), ["safety"] = ("Unsafe", "Safe"), ["tamper"] = ("Tampering", "OK"),
        ["running"] = ("Running", "Off"), ["plug"] = ("Plugged in", "Unplugged"), ["power"] = ("Power", "No power"),
        ["update"] = ("Update available", "Up to date"),
    };

    private static readonly Dictionary<string, string> EnglishStateLabels = new()
    {
        ["on"] = "On", ["off"] = "Off", ["open"] = "Open", ["closed"] = "Closed", ["opening"] = "Opening …",
        ["closing"] = "Closing …", ["locked"] = "Locked", ["unlocked"] = "Unlocked", ["locking"] = "Locking …",
        ["unlocking"] = "Unlocking …", ["jammed"] = "Jammed", ["home"] = "Home", ["not_home"] = "Away",
        ["playing"] = "Playing", ["paused"] = "Paused", ["idle"] = "Idle", ["standby"] = "Standby",
        ["unavailable"] = "unavailable", ["unknown"] = "unknown",
        ["armed_home"] = "Armed (home)", ["armed_away"] = "Armed (away)", ["armed_night"] = "Armed (night)",
        ["disarmed"] = "Disarmed", ["triggered"] = "Alarm!", ["arming"] = "Arming …", ["pending"] = "Pending …",
        ["heat"] = "Heat", ["cool"] = "Cool", ["heat_cool"] = "Heat/cool", ["auto"] = "Auto", ["dry"] = "Dry",
        ["fan_only"] = "Fan only", ["above_horizon"] = "Above horizon", ["below_horizon"] = "Below horizon",
    };

    private static Dictionary<string, (string On, string Off)> BinaryLabels => L.IsGerman ? GermanBinaryLabels : EnglishBinaryLabels;
    private static Dictionary<string, string> StateLabels => L.IsGerman ? GermanStateLabels : EnglishStateLabels;

    /// <summary>State as shown in the widget, translated and with units ("21,4 °C", "Offen", "An · 60 %").</summary>
    public static string FormatState(HaEntity e, CultureInfo? culture = null)
    {
        culture ??= CultureInfo.CurrentCulture;
        if (e.IsUnavailable) return StateLabels[e.State];

        switch (e.Domain)
        {
            case "binary_sensor":
                var labels = e.DeviceClass is { } dc && BinaryLabels.TryGetValue(dc, out var l) ? l : (StateLabels["on"], StateLabels["off"]);
                return e.State == "on" ? labels.Item1 : e.State == "off" ? labels.Item2 : e.State;
            case "light" when e.State == "on" && BrightnessPercent(e) is { } percent:
                return $"{StateLabels["on"]} · {percent} %";
            case "cover" when e.Attributes["current_position"] is JsonValue p && p.TryGetValue<double>(out var position) && e.State == "open":
                return L.T($"Offen · {position:0} %", $"Open · {position:0} %");
            case "climate":
                var mode = StateLabels.GetValueOrDefault(e.State, e.State);
                var current = Number(e.Attributes["current_temperature"]);
                var target = Number(e.Attributes["temperature"]);
                return current is null ? mode : target is null || e.State == "off"
                    ? $"{FormatNumber(current.Value, culture)} °C · {mode}"
                    : $"{FormatNumber(current.Value, culture)} → {FormatNumber(target.Value, culture)} °C";
            case "scene" or "script" or "button" or "input_button":
                return "";
        }

        if (e.DeviceClass == "timestamp" && DateTimeOffset.TryParse(e.State, CultureInfo.InvariantCulture, DateTimeStyles.None, out var time))
            return time.ToLocalTime().ToString("g", culture);
        if (double.TryParse(e.State, NumberStyles.Float, CultureInfo.InvariantCulture, out var number))
            return e.Unit is { Length: > 0 } unit ? $"{FormatNumber(number, culture)} {unit}" : FormatNumber(number, culture);
        return StateLabels.TryGetValue(e.State, out var label) ? label : e.State;
    }

    /// <summary>Short numbers: 2 decimals below 1, 1 below 100, none above (with thousands separator).</summary>
    public static string FormatNumber(double value, CultureInfo culture)
    {
        var magnitude = Math.Abs(value);
        var format = magnitude < 1 ? "0.##" : magnitude < 100 ? "0.#" : "#,##0";
        var text = value.ToString(format, culture);
        return text == "-0" ? "0" : text;
    }

    /// <summary>Rows for the widget: in configured order, or grouped by area (areas alphabetically, "Weitere" last).</summary>
    public static List<(string? Area, List<string> EntityIds)> Arrange(IReadOnlyList<string> configured, HaAreas areas, bool groupByArea)
    {
        if (!groupByArea) return [(null, configured.ToList())];
        return configured
            .GroupBy(id => areas.AreaOf(id))
            .OrderBy(g => g.Key is null)
            .ThenBy(g => g.Key, StringComparer.CurrentCultureIgnoreCase)
            .Select(g => (g.Key ?? (areas.AreaOfEntity.Count > 0 ? L.T("Weitere", "Other") : null), g.ToList()))
            .ToList();
    }

    public static string? Str(JsonNode? node) => node switch
    {
        JsonValue v when v.TryGetValue<string>(out var s) => s,
        JsonValue v => v.ToJsonString(),
        _ => null,
    };

    private static double? Number(JsonNode? node) =>
        node is JsonValue v && (v.TryGetValue<double>(out var d) || (v.TryGetValue<string>(out var s) && double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out d)))
            ? d
            : null;
}
