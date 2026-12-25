using System.Collections.Concurrent;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Paddock.Widgets;

public sealed class HomeAssistantException(string message, bool authenticationFailed = false) : Exception(message)
{
    public bool AuthenticationFailed { get; } = authenticationFailed;
}

/// <summary>
/// Minimal client for Home Assistant's WebSocket API: authenticate, send commands, receive results and
/// subscription events. Events are raised on the receive thread – callers marshal to their UI themselves.
/// </summary>
public sealed class HomeAssistantClient : IAsyncDisposable
{
    private const int MaxMessageBytes = 64 * 1024 * 1024; // get_states of a large installation is a few MB
    private static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(30);

    private readonly ClientWebSocket _socket = new();
    private readonly SemaphoreSlim _sendLock = new(1, 1);
    private readonly ConcurrentDictionary<int, TaskCompletionSource<JsonNode?>> _pending = new();
    private readonly ConcurrentDictionary<int, Action<JsonObject>> _subscriptions = new();
    private readonly CancellationTokenSource _stop = new();
    private readonly TaskCompletionSource _closed = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private int _nextId;

    private HomeAssistantClient() { }

    public string? Version { get; private set; }

    /// <summary>Completes when the connection ends (server gone, network lost, disposed).</summary>
    public Task Closed => _closed.Task;

    public static async Task<HomeAssistantClient> ConnectAsync(string baseUrl, string token, CancellationToken ct)
    {
        var uri = HomeAssistant.WebSocketUri(baseUrl);
        if (!NetworkSafety.MaySendCredentials(uri))
            throw new HomeAssistantException(L.T("Der Token wird nur über https:// gesendet (unverschlüsselt nur im Heimnetz). Bitte die Adresse mit https:// eintragen.",
                "The token is only sent over https:// (unencrypted only on your home network). Please enter the address with https://."));
        if (string.IsNullOrWhiteSpace(token))
            throw new HomeAssistantException(L.T("Kein Token eingetragen.", "No token entered."), authenticationFailed: true);

        var client = new HomeAssistantClient();
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(15));
            client._socket.Options.KeepAliveInterval = TimeSpan.FromSeconds(30);
            await client._socket.ConnectAsync(uri, timeout.Token);

            var hello = await client.ReceiveAsync(timeout.Token);
            if (HomeAssistant.Str(hello?["type"]) != "auth_required")
                throw new HomeAssistantException(L.T("Unerwartete Antwort – ist das wirklich Home Assistant?", "Unexpected answer – is this really Home Assistant?"));
            await client.SendAsync(HomeAssistant.AuthMessage(token.Trim()), timeout.Token);
            var auth = await client.ReceiveAsync(timeout.Token);
            switch (HomeAssistant.Str(auth?["type"]))
            {
                case "auth_ok":
                    client.Version = HomeAssistant.Str(auth?["ha_version"]);
                    break;
                case "auth_invalid":
                    throw new HomeAssistantException(L.T("Token abgelehnt – bitte einen neuen langlebigen Zugriffstoken erstellen (in Home Assistant unten links auf deinen Namen → Sicherheit).",
                        "Token refused – please create a new long-lived access token (in Home Assistant, your name at the bottom left → Security)."), authenticationFailed: true);
                default:
                    throw new HomeAssistantException(L.T("Anmeldung fehlgeschlagen: unerwartete Antwort.", "Login failed: unexpected answer."));
            }
            _ = Task.Run(client.ReceiveLoopAsync);
            return client;
        }
        catch
        {
            await client.DisposeAsync();
            throw;
        }
    }

    /// <summary>Sends a command and returns its "result" (throws <see cref="HomeAssistantException"/> on errors).</summary>
    public async Task<JsonNode?> RequestAsync(string type, JsonObject? fields = null, CancellationToken ct = default)
    {
        var id = Interlocked.Increment(ref _nextId);
        var reply = new TaskCompletionSource<JsonNode?>(TaskCreationOptions.RunContinuationsAsynchronously);
        _pending[id] = reply;
        try
        {
            await SendAsync(HomeAssistant.Command(id, type, fields), ct);
            return await reply.Task.WaitAsync(RequestTimeout, ct);
        }
        catch (TimeoutException)
        {
            throw new HomeAssistantException(L.T($"Keine Antwort auf \"{type}\".", $"No answer to \"{type}\"."));
        }
        finally
        {
            _pending.TryRemove(id, out _);
        }
    }

    /// <summary>Live states of the given entities ("subscribe_entities"); the first event contains all of them.</summary>
    public async Task SubscribeEntitiesAsync(IEnumerable<string> entityIds, Action<JsonObject> onEvent, CancellationToken ct = default)
    {
        var id = Interlocked.Increment(ref _nextId);
        var reply = new TaskCompletionSource<JsonNode?>(TaskCreationOptions.RunContinuationsAsynchronously);
        _subscriptions[id] = onEvent;
        _pending[id] = reply;
        try
        {
            await SendAsync(HomeAssistant.Command(id, "subscribe_entities", HomeAssistant.SubscribeEntitiesFields(entityIds)), ct);
            await reply.Task.WaitAsync(RequestTimeout, ct);
        }
        catch
        {
            _subscriptions.TryRemove(id, out _);
            throw;
        }
        finally
        {
            _pending.TryRemove(id, out _);
        }
    }

    public Task<JsonNode?> CallServiceAsync(string domain, string service, string entityId, JsonObject? data = null, CancellationToken ct = default) =>
        RequestAsync("call_service", HomeAssistant.CallServiceFields(domain, service, entityId, data), ct);

    private async Task ReceiveLoopAsync()
    {
        try
        {
            while (!_stop.IsCancellationRequested)
            {
                if (await ReceiveAsync(_stop.Token) is not JsonObject message) continue;
                var id = message["id"] is JsonValue v && v.TryGetValue<int>(out var i) ? i : 0;
                switch (HomeAssistant.Str(message["type"]))
                {
                    case "result":
                        if (!_pending.TryGetValue(id, out var reply)) break;
                        if (message["success"] is JsonValue ok && ok.TryGetValue<bool>(out var success) && success)
                            reply.TrySetResult(message["result"]?.DeepClone());
                        else
                            reply.TrySetException(new HomeAssistantException(HomeAssistant.Str(message["error"]?["message"]) ?? L.T("Home Assistant meldet einen Fehler.", "Home Assistant reports an error.")));
                        break;
                    case "pong":
                        if (_pending.TryGetValue(id, out var pong)) pong.TrySetResult(null);
                        break;
                    case "event":
                        if (_subscriptions.TryGetValue(id, out var handler) && message["event"] is JsonObject ev) handler(ev);
                        break;
                }
            }
        }
        catch (Exception ex) when (ex is WebSocketException or OperationCanceledException or HomeAssistantException or JsonException or IOException or ObjectDisposedException)
        {
            // connection ended; fall through
        }
        finally
        {
            foreach (var reply in _pending.Values) reply.TrySetException(new HomeAssistantException(L.T("Verbindung zu Home Assistant getrennt.", "Connection to Home Assistant lost.")));
            _closed.TrySetResult();
        }
    }

    private async Task SendAsync(string json, CancellationToken ct)
    {
        await _sendLock.WaitAsync(ct);
        try { await _socket.SendAsync(Encoding.UTF8.GetBytes(json), WebSocketMessageType.Text, true, ct); }
        finally { _sendLock.Release(); }
    }

    private async Task<JsonNode?> ReceiveAsync(CancellationToken ct)
    {
        var buffer = new byte[16 * 1024];
        using var message = new MemoryStream();
        while (true)
        {
            var part = await _socket.ReceiveAsync(buffer, ct);
            if (part.MessageType == WebSocketMessageType.Close)
                throw new HomeAssistantException(L.T("Home Assistant hat die Verbindung geschlossen.", "Home Assistant closed the connection."));
            message.Write(buffer, 0, part.Count);
            if (message.Length > MaxMessageBytes) throw new HomeAssistantException(L.T("Antwort von Home Assistant zu groß.", "The answer from Home Assistant is too large."));
            if (part.EndOfMessage) break;
        }
        message.Position = 0;
        return JsonNode.Parse(message);
    }

    public async ValueTask DisposeAsync()
    {
        _stop.Cancel();
        try
        {
            if (_socket.State == WebSocketState.Open)
            {
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(2));
                await _socket.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, null, timeout.Token);
            }
        }
        catch (Exception ex) when (ex is WebSocketException or OperationCanceledException) { }
        _socket.Dispose();
        _closed.TrySetResult();
    }
}
