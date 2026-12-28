namespace Paddock.Core.Startup;

/// <summary>What an existing autostart entry starts.</summary>
/// <param name="Enabled">False if the user switched the entry off (Task Scheduler, Task Manager).</param>
/// <param name="FileMissing">True only if the file is certainly gone, not if its drive just is not connected.</param>
/// <param name="Version">Null if it could not be read.</param>
public sealed record AutostartEntry(string? Path, bool Enabled, bool FileMissing, Version? Version);

public enum AutostartAction
{
    /// <summary>Leave the entry alone.</summary>
    Keep,
    /// <summary>It starts another Paddock that is not older: leave it alone, but tell so in the log.</summary>
    KeepOther,
    /// <summary>It starts an older or deleted Paddock: let it start the running one.</summary>
    TakeOver,
}

/// <summary>
/// Which Paddock starts with Windows? After an update to another folder, the entry still points to the old exe. That one
/// cannot read the newer config.json, and because only one instance runs per user, it also keeps the new one from starting.
/// </summary>
public static class AutostartDecision
{
    private const string ExeName = "Paddock.exe";

    /// <param name="mayChange">False for test runs, own data folders, portable mode and development builds.</param>
    public static AutostartAction Decide(AutostartEntry entry, string runningPath, Version? runningVersion, bool mayChange)
    {
        if (!mayChange || !entry.Enabled || !IsPaddock(entry.Path) || SamePath(entry.Path, runningPath)) return AutostartAction.Keep;
        if (entry.FileMissing) return AutostartAction.TakeOver;
        return entry.Version is { } theirs && runningVersion is { } ours && ours > theirs ? AutostartAction.TakeOver : AutostartAction.KeepOther;
    }

    public static bool IsPaddock(string? path) =>
        ExeName.Equals(Path.GetFileName(Clean(path)), StringComparison.OrdinalIgnoreCase);

    public static bool SamePath(string? a, string? b)
    {
        try { return Path.GetFullPath(Clean(a)).Equals(Path.GetFullPath(Clean(b)), StringComparison.OrdinalIgnoreCase); }
        catch (ArgumentException) { return false; } // empty
    }

    /// <summary>The program in a Run entry: <c>"C:\Tools\Paddock.exe" --autostart</c>, also without quotes.</summary>
    public static string? PathFromCommand(string? command)
    {
        var text = command?.Trim() ?? "";
        if (text.StartsWith('"'))
        {
            var end = text.IndexOf('"', 1);
            return end > 1 ? text[1..end] : null;
        }
        var exe = text.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
        return exe > 0 ? text[..(exe + 4)] : null;
    }

    /// <summary>The Task Scheduler and the registry may hold quoted paths and environment variables.</summary>
    public static string Clean(string? path) => Environment.ExpandEnvironmentVariables(path?.Trim().Trim('"') ?? "");
}
