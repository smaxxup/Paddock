using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json.Nodes;

namespace Paddock.Core.Tests;

/// <summary>
/// In-process stand-in for Home Assistant's WebSocket API (auth, get_states, registries, subscribe_entities,
/// call_service with toggle/turn_on/press, ping). Also used as a standalone mock for manual/render tests.
/// </summary>
public sealed class FakeHomeAssistant : IDisposable
{
    public const string ValidToken = "good-token";

    private readonly HttpListener _listener = new();
    private readonly CancellationTokenSource _stop = new();
    private readonly object _gate = new();

    public Dictionary<string, (string State, JsonObject Attributes)> States { get; } = new()
    {
        ["light.buero"] = ("on", new JsonObject { ["friendly_name"] = "Büro Decke", ["brightness"] = 153, ["supported_color_modes"] = new JsonArray("brightness") }),
        ["switch.kaffee"] = ("off", new JsonObject { ["friendly_name"] = "Kaffeemaschine" }),
        ["sensor.buero_temp"] = ("21.37", new JsonObject { ["friendly_name"] = "Büro Temperatur", ["unit_of_measurement"] = "°C", ["device_class"] = "temperature" }),
        ["binary_sensor.fenster"] = ("on", new JsonObject { ["friendly_name"] = "Fenster Wohnzimmer", ["device_class"] = "window" }),
        ["lock.haustuer"] = ("locked", new JsonObject { ["friendly_name"] = "Haustür" }),
        ["scene.film"] = ("2026-10-25T08:00:00+00:00", new JsonObject { ["friendly_name"] = "Filmabend" }),
        ["sensor.strom"] = ("1234.5", new JsonObject { ["friendly_name"] = "Hausverbrauch", ["unit_of_measurement"] = "W" }),
        ["sensor.diag"] = ("-62", new JsonObject { ["friendly_name"] = "WLAN-Signal", ["unit_of_measurement"] = "dBm" }),
    };

    public ConcurrentQueue<string> ServiceCalls { get; } = new();
    public int Port { get; }
    public string Url => $"http://localhost:{Port}";

    public FakeHomeAssistant(int port = 0)
    {
        Port = port > 0 ? port : FreePort();
        _listener.Prefixes.Add($"http://localhost:{Port}/");
        _listener.Start();
        _ = Task.Run(AcceptLoop);
    }

    private static int FreePort()
    {
        var l = new TcpListener(IPAddress.Loopback, 0);
        l.Start();
        var port = ((IPEndPoint)l.LocalEndpoint).Port;
        l.Stop();
        return port;
    }

    private async Task AcceptLoop()
    {
        while (!_stop.IsCancellationRequested)
        {
            HttpListenerContext ctx;
            try { ctx = await _listener.GetContextAsync(); }
            catch (Exception) { return; }
            if (!ctx.Request.IsWebSocketRequest || ctx.Request.Url?.AbsolutePath != "/api/websocket")
            {
                ctx.Response.StatusCode = 404;
                ctx.Response.Close();
                continue;
            }
            var ws = (await ctx.AcceptWebSocketAsync(null)).WebSocket;
            _ = Task.Run(() => Session(ws));
        }
    }

    private async Task Session(WebSocket ws)
    {
        var sendLock = new SemaphoreSlim(1, 1);
        async Task Send(JsonObject o)
        {
            await sendLock.WaitAsync();
            try { await ws.SendAsync(Encoding.UTF8.GetBytes(o.ToJsonString()), WebSocketMessageType.Text, true, _stop.Token); }
            finally { sendLock.Release(); }
        }

        var subscriptions = new List<(int Id, HashSet<string> Entities)>();
        try
        {
            await Send(new JsonObject { ["type"] = "auth_required", ["ha_version"] = "2026.10.0" });
            var auth = await Receive(ws);
            if (auth?["access_token"]?.GetValue<string>() != ValidToken)
            {
                await Send(new JsonObject { ["type"] = "auth_invalid", ["message"] = "Invalid access token or password" });
                await ws.CloseAsync(WebSocketCloseStatus.PolicyViolation, "auth", CancellationToken.None);
                return;
            }
            await Send(new JsonObject { ["type"] = "auth_ok", ["ha_version"] = "2026.10.0" });

            while (ws.State == WebSocketState.Open && await Receive(ws) is { } cmd)
            {
                var id = cmd["id"]!.GetValue<int>();
                JsonObject Result(JsonNode? r) => new() { ["id"] = id, ["type"] = "result", ["success"] = true, ["result"] = r };
                switch (cmd["type"]?.GetValue<string>())
                {
                    case "ping":
                        await Send(new JsonObject { ["id"] = id, ["type"] = "pong" });
                        break;
                    case "get_states":
                        JsonArray list;
                        lock (_gate)
                        {
                            list = new JsonArray(States.Select(s => (JsonNode)new JsonObject
                            {
                                ["entity_id"] = s.Key, ["state"] = s.Value.State, ["attributes"] = s.Value.Attributes.DeepClone(),
                            }).ToArray());
                        }
                        await Send(Result(list));
                        break;
                    case "config/area_registry/list":
                        await Send(Result(JsonNode.Parse("""[{"area_id":"buero","name":"Büro"},{"area_id":"wohnzimmer","name":"Wohnzimmer"}]""")));
                        break;
                    case "config/device_registry/list":
                        await Send(Result(JsonNode.Parse("""[{"id":"dev1","area_id":"wohnzimmer"}]""")));
                        break;
                    case "config/entity_registry/list":
                        await Send(Result(JsonNode.Parse("""
                            [{"entity_id":"light.buero","area_id":"buero"},
                             {"entity_id":"sensor.buero_temp","area_id":"buero"},
                             {"entity_id":"binary_sensor.fenster","device_id":"dev1"},
                             {"entity_id":"sensor.diag","area_id":"buero","entity_category":"diagnostic"}]
                            """)));
                        break;
                    case "subscribe_entities":
                        var ids = cmd["entity_ids"]!.AsArray().Select(n => n!.GetValue<string>()).ToHashSet();
                        subscriptions.Add((id, ids));
                        await Send(Result(null));
                        JsonObject added;
                        lock (_gate)
                        {
                            added = [];
                            foreach (var e in ids.Where(States.ContainsKey))
                                added[e] = new JsonObject { ["s"] = States[e].State, ["a"] = States[e].Attributes.DeepClone() };
                        }
                        await Send(new JsonObject { ["id"] = id, ["type"] = "event", ["event"] = new JsonObject { ["a"] = added } });
                        break;
                    case "call_service":
                        var domain = cmd["domain"]!.GetValue<string>();
                        var service = cmd["service"]!.GetValue<string>();
                        var target = cmd["target"]!["entity_id"]!.GetValue<string>();
                        ServiceCalls.Enqueue($"{domain}.{service} {target}{(cmd["service_data"] is { } d ? " " + d.ToJsonString() : "")}");
                        if (!States.ContainsKey(target))
                        {
                            await Send(new JsonObject { ["id"] = id, ["type"] = "result", ["success"] = false, ["error"] = new JsonObject { ["code"] = "not_found", ["message"] = "Entity not found" } });
                            break;
                        }
                        await Send(Result(new JsonObject { ["context"] = new JsonObject { ["id"] = "x" } }));
                        if (service == "toggle")
                        {
                            string next;
                            lock (_gate)
                            {
                                var current = States[target];
                                next = current.State == "on" ? "off" : "on";
                                States[target] = (next, current.Attributes);
                            }
                            foreach (var sub in subscriptions.Where(s => s.Entities.Contains(target)))
                                await Send(new JsonObject
                                {
                                    ["id"] = sub.Id, ["type"] = "event",
                                    ["event"] = new JsonObject { ["c"] = new JsonObject { [target] = new JsonObject { ["+"] = new JsonObject { ["s"] = next } } } },
                                });
                        }
                        break;
                    default:
                        await Send(new JsonObject { ["id"] = id, ["type"] = "result", ["success"] = false, ["error"] = new JsonObject { ["code"] = "unknown_command", ["message"] = "Unknown command." } });
                        break;
                }
            }
        }
        catch (Exception) { /* client gone */ }
    }

    private async Task<JsonNode?> Receive(WebSocket ws)
    {
        var buffer = new byte[64 * 1024];
        using var ms = new MemoryStream();
        while (true)
        {
            var r = await ws.ReceiveAsync(buffer, _stop.Token);
            if (r.MessageType == WebSocketMessageType.Close) return null;
            ms.Write(buffer, 0, r.Count);
            if (r.EndOfMessage) break;
        }
        return JsonNode.Parse(ms.ToArray());
    }

    public void Dispose()
    {
        _stop.Cancel();
        _listener.Close();
    }
}
