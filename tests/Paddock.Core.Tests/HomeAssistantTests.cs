using System.Globalization;
using System.Text.Json.Nodes;
using Paddock.Widgets;

namespace Paddock.Core.Tests;

public class HomeAssistantTests
{
    private static readonly CultureInfo German = CultureInfo.GetCultureInfo("de-DE");

    private static HaEntity E(string id, string state, string attributes = "{}") =>
        new(id, state, (JsonObject)JsonNode.Parse(attributes)!);

    [Theory]
    [InlineData("http://homeassistant.local:8123", "ws://homeassistant.local:8123/api/websocket")]
    [InlineData("https://ha.example.com/", "wss://ha.example.com/api/websocket")]
    [InlineData("https://ha.example.com/lovelace/0", "wss://ha.example.com/api/websocket")] // copied dashboard URL
    [InlineData("192.168.1.5:8123", "ws://192.168.1.5:8123/api/websocket")]
    public void WebSocketUri_FromBaseUrl(string url, string expected) =>
        Assert.Equal(expected, HomeAssistant.WebSocketUri(url).ToString());

    [Fact]
    public void WebSocket_TokenOnlyEncryptedOrInHomeNetwork()
    {
        Assert.True(NetworkSafety.MaySendCredentials(new Uri("wss://ha.example.com/api/websocket")));
        Assert.True(NetworkSafety.MaySendCredentials(new Uri("ws://homeassistant.local:8123/api/websocket")));
        Assert.False(NetworkSafety.MaySendCredentials(new Uri("ws://ha.example.com/api/websocket")));
    }

    [Fact]
    public void Commands_AreWellFormed()
    {
        Assert.Equal("""{"type":"auth","access_token":"abc"}""", HomeAssistant.AuthMessage("abc"));
        Assert.Equal("""{"id":7,"type":"call_service","domain":"light","service":"toggle","target":{"entity_id":"light.x"}}""",
            HomeAssistant.Command(7, "call_service", HomeAssistant.CallServiceFields("light", "toggle", "light.x")));
    }

    [Fact]
    public void EntityEvents_AddChangeRemove()
    {
        var states = new Dictionary<string, HaEntity>();
        HomeAssistant.ApplyEntityEvent(states, (JsonObject)JsonNode.Parse("""
            {"a":{"light.a":{"s":"on","a":{"friendly_name":"Lampe","brightness":255,"color_mode":"brightness"},"lc":1.0},
                  "sensor.t":{"s":"20.5","a":{"unit_of_measurement":"°C"}}}}
            """)!);
        Assert.Equal(2, states.Count);
        Assert.Equal("Lampe", states["light.a"].Name);

        HomeAssistant.ApplyEntityEvent(states, (JsonObject)JsonNode.Parse("""
            {"c":{"light.a":{"+":{"s":"off","lc":2.0},"-":{"a":["brightness","color_mode"]}},
                  "sensor.t":{"+":{"s":"21","a":{"friendly_name":"Temp"}}},
                  "sensor.unknown":{"+":{"s":"1"}}}}
            """)!);
        Assert.Equal("off", states["light.a"].State);
        Assert.Null(states["light.a"].Attributes["brightness"]);
        Assert.Equal("Lampe", states["light.a"].Name);              // untouched attributes stay
        Assert.Equal("Temp", states["sensor.t"].Name);
        Assert.Equal("°C", states["sensor.t"].Unit);
        Assert.False(states.ContainsKey("sensor.unknown"));         // changes for unknown entities are ignored

        HomeAssistant.ApplyEntityEvent(states, (JsonObject)JsonNode.Parse("""{"r":["sensor.t"]}""")!);
        Assert.Equal(["light.a"], states.Keys);
    }

    [Fact]
    public void Areas_EntityBeatsDevice_InternalEntitiesFlagged()
    {
        var areas = HomeAssistant.ParseAreas(
            JsonNode.Parse("""[{"area_id":"a1","name":"Büro"},{"area_id":"a2","name":"Küche"}]"""),
            JsonNode.Parse("""[{"id":"d1","area_id":"a2"}]"""),
            JsonNode.Parse("""
                [{"entity_id":"light.x","device_id":"d1"},
                 {"entity_id":"light.y","device_id":"d1","area_id":"a1"},
                 {"entity_id":"sensor.rssi","device_id":"d1","entity_category":"diagnostic"},
                 {"entity_id":"switch.old","disabled_by":"user"},
                 {"entity_id":"sensor.free"}]
                """));
        Assert.Equal("Küche", areas.AreaOf("light.x"));
        Assert.Equal("Büro", areas.AreaOf("light.y"));
        Assert.Null(areas.AreaOf("sensor.free"));
        Assert.Contains("sensor.rssi", areas.Internal);
        Assert.Contains("switch.old", areas.Internal);
        Assert.DoesNotContain("light.x", areas.Internal);
    }

    [Theory]
    [InlineData("light.a", "{}", HaControl.Toggle)]
    [InlineData("switch.a", "{}", HaControl.Toggle)]
    [InlineData("cover.rollo", """{"device_class":"shutter"}""", HaControl.Toggle)]
    [InlineData("cover.garage", """{"device_class":"garage"}""", HaControl.None)] // never open the garage by misclick
    [InlineData("lock.haustuer", "{}", HaControl.None)]
    [InlineData("alarm_control_panel.haus", "{}", HaControl.None)]
    [InlineData("scene.film", "{}", HaControl.Press)]
    [InlineData("button.neustart", "{}", HaControl.Press)]
    [InlineData("sensor.t", "{}", HaControl.None)]
    public void Controls_SafeByDomain(string id, string attributes, HaControl expected) =>
        Assert.Equal(expected, HomeAssistant.ControlFor(E(id, "off", attributes)));

    [Fact]
    public void Services_ForClicks()
    {
        Assert.Equal(("light", "toggle"), HomeAssistant.ServiceFor(E("light.a", "on")));
        Assert.Equal(("scene", "turn_on"), HomeAssistant.ServiceFor(E("scene.a", "x")));
        Assert.Equal(("button", "press"), HomeAssistant.ServiceFor(E("button.a", "x")));
        Assert.Null(HomeAssistant.ServiceFor(E("lock.a", "locked")));
    }

    [Theory]
    [InlineData("sensor.t", "21.37", """{"unit_of_measurement":"°C"}""", "21,4 °C")]
    [InlineData("sensor.p", "1234.5", """{"unit_of_measurement":"W"}""", "1.235 W")]
    [InlineData("sensor.price", "0.2534", """{"unit_of_measurement":"€/kWh"}""", "0,25 €/kWh")]
    [InlineData("sensor.n", "-0.001", "{}", "0")]
    [InlineData("sensor.text", "Waschen", "{}", "Waschen")]
    [InlineData("sensor.t", "unavailable", "{}", "nicht verfügbar")]
    [InlineData("binary_sensor.f", "on", """{"device_class":"window"}""", "Offen")]
    [InlineData("binary_sensor.m", "off", """{"device_class":"motion"}""", "Ruhe")]
    [InlineData("binary_sensor.x", "on", "{}", "An")]
    [InlineData("light.a", "on", """{"brightness":153}""", "An · 60 %")]
    [InlineData("light.a", "off", "{}", "Aus")]
    [InlineData("lock.a", "locked", "{}", "Verriegelt")]
    [InlineData("cover.r", "open", """{"current_position":40}""", "Offen · 40 %")]
    [InlineData("climate.wz", "heat", """{"current_temperature":20.5,"temperature":22}""", "20,5 → 22 °C")]
    [InlineData("person.max", "not_home", "{}", "Unterwegs")]
    [InlineData("scene.film", "2026-10-25T08:00:00+00:00", "{}", "")]
    public void FormatState_German(string id, string state, string attributes, string expected) =>
        Assert.Equal(expected, HomeAssistant.FormatState(E(id, state, attributes), German));

    [Fact]
    public void Brightness_OnlyForDimmableLights()
    {
        Assert.True(HomeAssistant.SupportsBrightness(E("light.a", "off", """{"supported_color_modes":["brightness"]}""")));
        Assert.False(HomeAssistant.SupportsBrightness(E("light.a", "off", """{"supported_color_modes":["onoff"]}""")));
        Assert.False(HomeAssistant.SupportsBrightness(E("switch.a", "on", """{"brightness":100}""")));
    }

    [Fact]
    public void Arrange_GroupsByArea_KeepsOrderInside()
    {
        var areas = new HaAreas(new Dictionary<string, string> { ["a"] = "Wohnzimmer", ["b"] = "Büro", ["c"] = "Wohnzimmer" }, new HashSet<string>());
        var rows = HomeAssistant.Arrange(["c", "x", "a", "b"], areas, groupByArea: true);
        Assert.Equal(["Büro", "Wohnzimmer", "Weitere"], rows.Select(r => r.Area));
        Assert.Equal(["c", "a"], rows[1].EntityIds);
        Assert.Equal(["c", "x", "a", "b"], HomeAssistant.Arrange(["c", "x", "a", "b"], areas, groupByArea: false).Single().EntityIds);
    }

    // --- end to end against a fake Home Assistant -------------------------------------------------------------

    [Fact]
    public async Task Client_LoadsStates_SubscribesAndToggles()
    {
        using var ha = new FakeHomeAssistant();
        await using var client = await HomeAssistantClient.ConnectAsync(ha.Url, FakeHomeAssistant.ValidToken, CancellationToken.None);
        Assert.Equal("2026.10.0", client.Version);

        var all = HomeAssistant.ParseStates(await client.RequestAsync("get_states"));
        Assert.Contains(all, e => e.EntityId == "sensor.buero_temp" && e.State == "21.37");

        var areas = HomeAssistant.ParseAreas(
            await client.RequestAsync("config/area_registry/list"),
            await client.RequestAsync("config/device_registry/list"),
            await client.RequestAsync("config/entity_registry/list"));
        Assert.Equal("Wohnzimmer", areas.AreaOf("binary_sensor.fenster"));

        var states = new Dictionary<string, HaEntity>();
        var changed = new TaskCompletionSource();
        var events = 0;
        await client.SubscribeEntitiesAsync(["switch.kaffee", "light.buero"], ev =>
        {
            lock (states) HomeAssistant.ApplyEntityEvent(states, ev);
            if (Interlocked.Increment(ref events) == 2) changed.TrySetResult();
        });

        await client.CallServiceAsync("switch", "toggle", "switch.kaffee");
        await changed.Task.WaitAsync(TimeSpan.FromSeconds(5));
        lock (states)
        {
            Assert.Equal("on", states["switch.kaffee"].State);
            Assert.Equal("on", states["light.buero"].State);
        }
        Assert.Equal(["switch.toggle switch.kaffee"], ha.ServiceCalls);
    }

    [Fact]
    public async Task Client_WrongToken_IsReportedAsAuthenticationError()
    {
        using var ha = new FakeHomeAssistant();
        var ex = await Assert.ThrowsAsync<HomeAssistantException>(() => HomeAssistantClient.ConnectAsync(ha.Url, "wrong", CancellationToken.None));
        Assert.True(ex.AuthenticationFailed);
    }

    [Fact]
    public async Task Client_ServiceError_Throws_AndConnectionSurvives()
    {
        using var ha = new FakeHomeAssistant();
        await using var client = await HomeAssistantClient.ConnectAsync(ha.Url, FakeHomeAssistant.ValidToken, CancellationToken.None);
        var ex = await Assert.ThrowsAsync<HomeAssistantException>(() => client.CallServiceAsync("light", "toggle", "light.gibtsnicht"));
        Assert.Equal("Entity not found", ex.Message);
        Assert.NotNull(await client.RequestAsync("get_states")); // still usable
    }

    [Fact]
    public async Task Client_RefusesPlainTextTokenToInternetHost() =>
        await Assert.ThrowsAsync<HomeAssistantException>(() => HomeAssistantClient.ConnectAsync("http://ha.example.com", "t", CancellationToken.None));

    [Fact]
    public async Task Client_ServerGone_ClosedCompletes()
    {
        var ha = new FakeHomeAssistant();
        await using var client = await HomeAssistantClient.ConnectAsync(ha.Url, FakeHomeAssistant.ValidToken, CancellationToken.None);
        ha.Dispose();
        await client.Closed.WaitAsync(TimeSpan.FromSeconds(10));
    }
}
