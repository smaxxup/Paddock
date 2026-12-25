using System.IO.Pipes;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Windows.Threading;
using Paddock.Core.Control;

namespace Paddock.App.Infrastructure;

/// <summary>
/// Named pipe for <see cref="ControlProtocol"/>. Only the signed-in user can connect (PipeOptions.CurrentUserOnly);
/// there is no network listener. Commands run on the UI thread; subscribers get the state when it changes.
/// </summary>
internal sealed class ControlServer : IDisposable
{
    private const int MaxClients = 8;
    private readonly string _pipeName = ControlProtocol.PipeName(Environment.UserName);
    private readonly Dispatcher _ui;
    private readonly Func<JsonObject, JsonObject> _handle;
    private readonly Func<JsonObject> _state;
    private readonly CancellationTokenSource _cts = new();
    private readonly List<Client> _subscribers = [];
    private readonly DispatcherTimer _push;
    private string? _lastState;
    private int _clients;

    private sealed class Client(StreamWriter writer)
    {
        private readonly SemaphoreSlim _lock = new(1, 1);

        public async Task SendAsync(JsonObject message)
        {
            await _lock.WaitAsync();
            try { await writer.WriteLineAsync(message.ToJsonString()); await writer.FlushAsync(); }
            finally { _lock.Release(); }
        }
    }

    /// <param name="handle">Executes a validated request on the UI thread and returns the answer fields.</param>
    /// <param name="state">Current state, built on the UI thread.</param>
    public ControlServer(Dispatcher ui, Func<JsonObject, JsonObject> handle, Func<JsonObject> state)
    {
        _ui = ui;
        _handle = handle;
        _state = state;
        _push = new DispatcherTimer(DispatcherPriority.Background, ui) { Interval = TimeSpan.FromSeconds(1) };
        _push.Tick += (_, _) => PushIfChanged();
    }

    public void Start()
    {
        _push.Start();
        _ = Task.Run(AcceptLoopAsync);
    }

    private async Task AcceptLoopAsync()
    {
        while (!_cts.IsCancellationRequested)
        {
            NamedPipeServerStream pipe;
            try
            {
                pipe = new NamedPipeServerStream(_pipeName, PipeDirection.InOut, NamedPipeServerStream.MaxAllowedServerInstances,
                    PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                await pipe.WaitForConnectionAsync(_cts.Token);
            }
            catch (OperationCanceledException) { return; }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Log.Warn(L.T($"Steuerschnittstelle: {ex.Message}", $"Control interface: {ex.Message}"));
                await Task.Delay(TimeSpan.FromSeconds(5));
                continue;
            }
            if (Interlocked.Increment(ref _clients) > MaxClients)
            {
                Interlocked.Decrement(ref _clients);
                await pipe.DisposeAsync();
                continue;
            }
            _ = Task.Run(() => ServeAsync(pipe));
        }
    }

    private async Task ServeAsync(NamedPipeServerStream pipe)
    {
        Client? client = null;
        try
        {
            using var reader = new StreamReader(pipe, new UTF8Encoding(false));
            await using var writer = new StreamWriter(pipe, new UTF8Encoding(false)) { NewLine = "\n" };
            client = new Client(writer);
            while (!_cts.IsCancellationRequested && pipe.IsConnected)
            {
                var line = await ReadLineAsync(reader);
                if (line is null) break;
                if (line.Length == 0) continue;
                await client.SendAsync(await AnswerAsync(line, client));
            }
        }
        catch (Exception ex) when (ex is IOException or ObjectDisposedException or OperationCanceledException) { }
        finally
        {
            if (client is not null) lock (_subscribers) _subscribers.Remove(client);
            Interlocked.Decrement(ref _clients);
            await pipe.DisposeAsync();
        }
    }

    /// <summary>Like ReadLineAsync, but a client sending megabytes without a newline is cut off.</summary>
    private async Task<string?> ReadLineAsync(StreamReader reader)
    {
        var sb = new StringBuilder();
        var buffer = new char[1];
        while (true)
        {
            var n = await reader.ReadAsync(buffer, _cts.Token);
            if (n == 0) return sb.Length > 0 ? sb.ToString() : null;
            if (buffer[0] == '\n') return sb.ToString().TrimEnd('\r');
            if (sb.Length >= ControlProtocol.MaxLineLength) throw new IOException(L.T("Zeile zu lang.", "Line too long."));
            sb.Append(buffer[0]);
        }
    }

    private async Task<JsonObject> AnswerAsync(string line, Client client)
    {
        JsonObject? request;
        try { request = JsonNode.Parse(line) as JsonObject; }
        catch (JsonException) { request = null; }
        if (request is null) return Error(null, L.T("Kein gültiges JSON-Objekt.", "Not a valid JSON object."));
        var id = request["id"]?.DeepClone();
        if (ControlProtocol.Validate(request) is { } problem) return Error(id, problem);

        JsonObject answer;
        try
        {
            if (ControlProtocol.Str(request, "cmd") == "subscribe")
            {
                lock (_subscribers) if (!_subscribers.Contains(client)) _subscribers.Add(client);
                answer = new JsonObject { ["state"] = await _ui.InvokeAsync(_state) };
            }
            else answer = await _ui.InvokeAsync(() => _handle(request));
        }
        catch (Exception ex)
        {
            Log.Error(L.T("Steuerbefehl fehlgeschlagen", "Control command failed"), ex);
            return Error(id, L.T("Interner Fehler.", "Internal error."));
        }
        answer["id"] = id;
        answer["ok"] ??= true;
        return answer;
    }

    private static JsonObject Error(JsonNode? id, string message) => new() { ["id"] = id, ["ok"] = false, ["error"] = message };

    private void PushIfChanged()
    {
        Client[] targets;
        lock (_subscribers) targets = [.. _subscribers];
        if (targets.Length == 0) { _lastState = null; return; }
        var state = _state();
        var json = state.ToJsonString();
        if (json == _lastState) return;
        _lastState = json;
        foreach (var target in targets)
            _ = SendSafeAsync(target, new JsonObject { ["event"] = "state", ["state"] = state.DeepClone() });
    }

    /// <summary>Sends the state right away (after a command), not only at the next tick.</summary>
    public void NotifyChanged() => _ui.BeginInvoke(DispatcherPriority.Background, PushIfChanged);

    private async Task SendSafeAsync(Client client, JsonObject message)
    {
        try { await client.SendAsync(message); }
        catch (Exception ex) when (ex is IOException or ObjectDisposedException) { lock (_subscribers) _subscribers.Remove(client); }
    }

    public void Dispose()
    {
        _push.Stop();
        _cts.Cancel();
    }
}
