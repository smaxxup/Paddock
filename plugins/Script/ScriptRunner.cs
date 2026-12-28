using System.ComponentModel;
using System.Diagnostics;

namespace Paddock.Widgets;

public sealed record ScriptResult(string Output, string Errors, int ExitCode);

/// <summary>The script could not be run to its end; the message is meant for the user.</summary>
public sealed class ScriptException(string message) : Exception(message);

public static class ScriptRunner
{
    private const int MaxOutput = 1024 * 1024, MaxErrors = 64 * 1024;

    /// <summary>
    /// Runs the command hidden and returns what it printed. The process and everything it started is ended when the
    /// time is up, when it prints too much and when <paramref name="ct"/> is cancelled.
    /// </summary>
    public static async Task<ScriptResult> RunAsync(string command, string arguments, TimeSpan timeout, CancellationToken ct)
    {
        using var process = new Process();
        process.StartInfo = new ProcessStartInfo(command, arguments)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            WorkingDirectory = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
        };
        process.StartInfo.Environment["PYTHONUTF8"] = "1"; // Python would otherwise use the ANSI code page

        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        try { process.Start(); }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException)
        {
            throw new ScriptException(L.T($"„{command}“ lässt sich nicht starten: {ex.Message}", $"“{command}” cannot be started: {ex.Message}"));
        }
        limit.CancelAfter(timeout);
        try
        {
            process.StandardInput.Close(); // a script that asks for input ends instead of waiting
            var output = ReadAsync(process.StandardOutput.BaseStream, MaxOutput, limit.Token);
            var errors = ReadAsync(process.StandardError.BaseStream, MaxErrors, limit.Token);
            // WaitAsync: a pipe that a child still holds open must not outlast the time limit.
            await Task.WhenAll(output, errors, process.WaitForExitAsync(limit.Token)).WaitAsync(limit.Token).ConfigureAwait(false);
            if (output.Result.Length > MaxOutput) throw new ScriptException(L.T("Die Ausgabe ist zu groß (über 1 MB).", "The output is too large (over 1 MB)."));
            return new ScriptResult(ScriptOutput.Decode(output.Result), ScriptOutput.Decode(errors.Result), process.ExitCode);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new ScriptException(L.T($"Nach {timeout.TotalSeconds:0} Sekunden abgebrochen.", $"Stopped after {timeout.TotalSeconds:0} seconds."));
        }
        catch (IOException ex) { throw new ScriptException(ex.Message); }
        finally { End(process); }
    }

    /// <summary>Reads to the end but keeps only the first bytes (one more than allowed, to notice it).</summary>
    private static async Task<byte[]> ReadAsync(Stream stream, int max, CancellationToken ct)
    {
        using var kept = new MemoryStream();
        var buffer = new byte[16 * 1024];
        int read;
        while ((read = await stream.ReadAsync(buffer, ct).ConfigureAwait(false)) > 0)
            kept.Write(buffer, 0, (int)Math.Min(read, max + 1 - kept.Length));
        return kept.ToArray();
    }

    private static void End(Process process)
    {
        try { if (!process.HasExited) process.Kill(entireProcessTree: true); }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or AggregateException) { } // ended meanwhile
    }
}
