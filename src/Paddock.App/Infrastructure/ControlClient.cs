using System.IO.Pipes;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Paddock.Core.Control;

namespace Paddock.App.Infrastructure;

/// <summary>Sends one command to the running Paddock ("Paddock.exe --toggle" from a shortcut, script or Stream Deck).</summary>
internal static class ControlClient
{
    /// <returns>Null on success, otherwise why it did not work.</returns>
    public static string? Send(JsonObject request)
    {
        try
        {
            using var pipe = new NamedPipeClientStream(".", ControlProtocol.PipeName(Environment.UserName), PipeDirection.InOut, PipeOptions.CurrentUserOnly);
            pipe.Connect(3000);
            using var writer = new StreamWriter(pipe, new UTF8Encoding(false), leaveOpen: true) { NewLine = "\n", AutoFlush = true };
            using var reader = new StreamReader(pipe, new UTF8Encoding(false), leaveOpen: true);
            writer.WriteLine(request.ToJsonString());
            var answer = reader.ReadLine() is { } line ? JsonNode.Parse(line) as JsonObject : null;
            if (answer?["ok"]?.GetValue<bool>() == true) return null;
            return answer is not null ? ControlProtocol.Str(answer, "error") ?? L.T("Befehl abgelehnt.", "Command refused.") : L.T("Keine Antwort.", "No answer.");
        }
        catch (TimeoutException) { return L.T("Paddock antwortet nicht.", "Paddock does not answer."); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException) { return ex.Message; }
    }
}
