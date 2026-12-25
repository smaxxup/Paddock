using Microsoft.VisualBasic.FileIO;
using Paddock.Core.Files;

namespace Paddock.App.Infrastructure;

/// <summary>
/// File moves/copies through the shell engine: Explorer's progress, conflict and error dialogs,
/// so behaviour matches what users know from Explorer.
/// </summary>
internal static class FileOps
{
    /// <returns>The resulting paths of items that were transferred.</returns>
    public static List<string> Transfer(IEnumerable<string> sources, string targetFolder, bool copy, bool showUi = true)
    {
        var result = new List<string>();
        Directory.CreateDirectory(targetFolder);
        foreach (var src in sources)
        {
            var dest = Path.Combine(targetFolder, Path.GetFileName(src.TrimEnd(Path.DirectorySeparatorChar)));
            if (string.Equals(Path.GetFullPath(src), Path.GetFullPath(dest), StringComparison.OrdinalIgnoreCase))
            {
                result.Add(dest); // already there
                continue;
            }
            try
            {
                var ui = showUi ? UIOption.AllDialogs : UIOption.OnlyErrorDialogs;
                if (Directory.Exists(src))
                {
                    if (copy) FileSystem.CopyDirectory(src, dest, ui, UICancelOption.DoNothing);
                    else FileSystem.MoveDirectory(src, dest, ui, UICancelOption.DoNothing);
                }
                else if (File.Exists(src))
                {
                    if (copy) FileSystem.CopyFile(src, dest, ui, UICancelOption.DoNothing);
                    else FileSystem.MoveFile(src, dest, ui, UICancelOption.DoNothing);
                }
                else continue;
                if (File.Exists(dest) || Directory.Exists(dest)) result.Add(dest);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or OperationCanceledException)
            {
                Log.Warn(L.T($"{(copy ? "Kopieren" : "Verschieben")} von {src} nach {targetFolder} fehlgeschlagen: {ex.Message}",
                    $"{(copy ? "Copying" : "Moving")} {src} to {targetFolder} failed: {ex.Message}"));
            }
        }
        return result;
    }

    /// <summary>Recycle bin by default (like Explorer's Del); permanently only with confirmation dialog.</summary>
    public static void Delete(IEnumerable<string> paths, bool permanently)
    {
        var recycle = permanently ? RecycleOption.DeletePermanently : RecycleOption.SendToRecycleBin;
        var ui = permanently ? UIOption.AllDialogs : UIOption.OnlyErrorDialogs;
        foreach (var path in paths)
        {
            try
            {
                if (Directory.Exists(path)) FileSystem.DeleteDirectory(path, ui, recycle, UICancelOption.ThrowException);
                else if (File.Exists(path)) FileSystem.DeleteFile(path, ui, recycle, UICancelOption.ThrowException);
            }
            catch (OperationCanceledException) { return; } // user said no: stop asking for the rest
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Log.Warn(L.T($"Löschen von {path} fehlgeschlagen: {ex.Message}", $"Deleting {path} failed: {ex.Message}"));
            }
        }
    }

    /// <summary>Moves a single item to an exact destination path, also to another drive; never overwrites. Any thread.</summary>
    public static bool MoveExact(string source, string destination)
    {
        try
        {
            if (File.Exists(destination) || Directory.Exists(destination))
            {
                Log.Warn(L.T($"Ziel existiert bereits, übersprungen: {destination}", $"Target already exists, skipped: {destination}"));
                return false;
            }
            if (!SafeMove.Move(source, destination))
            {
                Log.Warn(L.T($"Nach {destination} kopiert, aber {source} ließ sich nicht vollständig entfernen (in Benutzung oder gerade geändert).",
                    $"Copied to {destination}, but {source} could not be removed completely (in use or just changed)."));
                return false;
            }
            Log.Info(L.T($"Verschoben: {source} → {destination}", $"Moved: {source} → {destination}"));
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Warn(L.T($"Verschieben fehlgeschlagen {source} → {destination}: {ex.Message}", $"Moving failed {source} → {destination}: {ex.Message}"));
            return false;
        }
    }
}
