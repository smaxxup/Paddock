namespace Paddock.Core.Files;

/// <summary>
/// Moves a file or folder to an exact path, also to another drive, without ever overwriting anything.
/// Across drives Windows can only copy and delete: the copy is made under a temporary name next to the destination and
/// renamed when it is complete, and only then the source is removed. An interrupted move (disk full, Paddock closed)
/// therefore leaves the source untouched and no half-copied item under the real name.
/// </summary>
public static class SafeMove
{
    public const string PartialSuffix = ".paddock-part";
    private const int NotSameDevice = unchecked((int)0x80070011);

    /// <returns>False if everything arrived but parts of the source could not be removed (e.g. a file is in use).</returns>
    /// <exception cref="IOException">Nothing was moved; the source is unchanged.</exception>
    public static bool Move(string source, string destination)
    {
        source = Path.TrimEndingDirectorySeparator(Path.GetFullPath(source));
        destination = Path.TrimEndingDirectorySeparator(Path.GetFullPath(destination));
        ThrowIfExists(destination);
        Directory.CreateDirectory(Path.GetDirectoryName(destination)!);

        if (string.Equals(Path.GetPathRoot(source), Path.GetPathRoot(destination), StringComparison.OrdinalIgnoreCase))
        {
            try
            {
                if (Directory.Exists(source)) Directory.Move(source, destination);
                else File.Move(source, destination);
                return true;
            }
            catch (IOException ex) when (ex.HResult == NotSameDevice) { /* another volume mounted into a folder */ }
        }
        return CopyThenDelete(source, destination);
    }

    /// <summary>The way across drives (public for tests, which only have one drive).</summary>
    public static bool CopyThenDelete(string source, string destination)
    {
        ThrowIfExists(destination);
        var partial = destination + PartialSuffix;
        DeletePartial(partial); // left over from an interrupted move

        var files = new List<CopiedFile>();
        var folders = new List<string>(); // parents before their children
        try
        {
            if (Directory.Exists(source))
            {
                CopyFolder(new DirectoryInfo(source), partial, files, folders);
                Directory.Move(partial, destination);
            }
            else
            {
                CopyFile(new FileInfo(source), partial, files);
                File.Move(partial, destination);
            }
        }
        catch
        {
            try { DeletePartial(partial); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { /* removed by the next attempt */ }
            throw;
        }
        return DeleteSource(files, folders);
    }

    private sealed record CopiedFile(string Path, long Length, DateTime ModifiedUtc);

    private static void CopyFile(FileInfo file, string target, List<CopiedFile> files)
    {
        ThrowIfLink(file);
        files.Add(new CopiedFile(file.FullName, file.Length, file.LastWriteTimeUtc));
        file.CopyTo(target);
    }

    private static void CopyFolder(DirectoryInfo folder, string target, List<CopiedFile> files, List<string> folders)
    {
        ThrowIfLink(folder);
        folders.Add(folder.FullName);
        var copy = Directory.CreateDirectory(target);
        foreach (var entry in folder.EnumerateFileSystemInfos())
        {
            var to = Path.Combine(target, entry.Name);
            if (entry is DirectoryInfo sub) CopyFolder(sub, to, files, folders);
            else CopyFile((FileInfo)entry, to, files);
        }
        // Folders with their own icon carry attributes; rules look at the date. Set last: adding files changes the date.
        copy.LastWriteTimeUtc = folder.LastWriteTimeUtc;
        copy.Attributes = folder.Attributes;
    }

    /// <summary>Removes only what was copied: a file added or changed in the meantime stays where it is.</summary>
    private static bool DeleteSource(List<CopiedFile> files, List<string> folders)
    {
        var complete = true;
        foreach (var file in files)
            complete &= TryDelete(() =>
            {
                var now = new FileInfo(file.Path);
                if (!now.Exists) return true;
                if (now.Length != file.Length || now.LastWriteTimeUtc != file.ModifiedUtc) return false;
                if (now.IsReadOnly) now.IsReadOnly = false;
                now.Delete();
                return true;
            });
        foreach (var folder in Enumerable.Reverse(folders))
            complete &= TryDelete(() =>
            {
                if (Directory.EnumerateFileSystemEntries(folder).Any()) return false;
                File.SetAttributes(folder, FileAttributes.Directory); // read-only folders can't be removed
                Directory.Delete(folder);
                return true;
            });
        return complete;
    }

    private static bool TryDelete(Func<bool> delete)
    {
        try { return delete(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }
    }

    private static void DeletePartial(string partial)
    {
        if (File.Exists(partial))
        {
            File.SetAttributes(partial, FileAttributes.Normal);
            File.Delete(partial);
        }
        else if (Directory.Exists(partial))
        {
            foreach (var entry in new DirectoryInfo(partial).EnumerateFileSystemInfos("*", SearchOption.AllDirectories))
                entry.Attributes = entry is DirectoryInfo ? FileAttributes.Directory : FileAttributes.Normal;
            File.SetAttributes(partial, FileAttributes.Directory);
            Directory.Delete(partial, recursive: true);
        }
    }

    private static void ThrowIfExists(string destination)
    {
        if (File.Exists(destination) || Directory.Exists(destination)) throw new IOException(L.T($"Ziel existiert bereits: {destination}", $"Target already exists: {destination}"));
    }

    /// <summary>Following a link would copy (and then delete) files that live somewhere else.</summary>
    private static void ThrowIfLink(FileSystemInfo entry)
    {
        if (entry.LinkTarget is not null)
            throw new IOException(L.T($"{entry.FullName} ist ein Link auf einen anderen Ort und wird nicht auf ein anderes Laufwerk verschoben.",
                $"{entry.FullName} is a link to another place and is not moved to another drive."));
    }
}
