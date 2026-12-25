using System.Diagnostics;
using Microsoft.Win32;
using Paddock.Core.Import;

namespace Paddock.App.Infrastructure;

/// <summary>Where the supported desktop organizer keeps its layout on this PC. Read only – its data is never changed.</summary>
internal static class OrganizerSource
{
    // Fixed names of the other program, needed to find its data.
    private const string RegistryKey = @"Software\Stardock\Fences", ProcessName = "Fences";
    public static readonly string SnapshotFolder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Stardock", ProcessName, "Backups");

    /// <summary>The current layout (registry), else the newest snapshot file; null if it was never used here.</summary>
    public static (OrganizerLayout Layout, string Description)? FindCurrent()
    {
        try
        {
            if (FromRegistry() is { Boxes.Count: > 0 } layout) return (layout, L.T("aktuelle Anordnung", "current layout"));
        }
        catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or IOException)
        {
            Log.Warn(L.T($"Anordnung in der Registry nicht lesbar: {ex.Message}", $"Cannot read the layout in the registry: {ex.Message}"));
        }
        var newest = Directory.Exists(SnapshotFolder)
            ? new DirectoryInfo(SnapshotFolder).EnumerateFiles("*.xml").OrderByDescending(f => f.LastWriteTimeUtc).FirstOrDefault()
            : null;
        return newest is not null && FromFile(newest.FullName) is { Boxes.Count: > 0 } snapshot
            ? (snapshot, L.T($"Sicherung vom {newest.LastWriteTime:g}", $"backup from {newest.LastWriteTime:g}"))
            : null;
    }

    private static OrganizerLayout? FromRegistry()
    {
        using var root = Registry.CurrentUser.OpenSubKey(RegistryKey);
        using var groups = root?.OpenSubKey("Groups");
        using var icons = root?.OpenSubKey("Icons");
        if (groups is null) return null;
        var boxValues = groups.GetValueNames().Where(n => n.Length > 0).Select(n => groups.GetValue(n) as string).OfType<string>();
        var iconValues = icons?.GetValueNames().Where(n => n.Length > 0)
            .Select(n => (Name: n, Value: icons.GetValue(n) as string)).Where(v => v.Value is not null)
            .Select(v => KeyValuePair.Create(v.Name, v.Value!)) ?? [];
        return OrganizerImport.Parse(boxValues.ToList(), iconValues.ToList());
    }

    public static OrganizerLayout? FromFile(string path)
    {
        try { return OrganizerImport.ParseSnapshot(File.ReadAllText(path)); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Xml.XmlException)
        {
            Log.Warn(L.T($"Sicherung {path} nicht lesbar: {ex.Message}", $"Cannot read the backup {path}: {ex.Message}"));
            return null;
        }
    }

    /// <summary>The other organizer draws its own boxes; both at once would overlap.</summary>
    public static bool IsRunning() =>
        Process.GetProcesses().Any(p =>
        {
            try { return p.ProcessName.StartsWith(ProcessName, StringComparison.OrdinalIgnoreCase); }
            catch (InvalidOperationException) { return false; }
            finally { p.Dispose(); }
        });
}
