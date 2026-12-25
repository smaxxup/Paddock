using System.IO.Compression;

namespace Paddock.Core.Plugins;

/// <summary>Installs plugins from a zip file (plugin.json at the top or in a single folder) and removes them again.</summary>
public static class PluginPackage
{
    private const int MaxFiles = 2000;
    private const long MaxBytes = 300L * 1024 * 1024;

    /// <summary>Reads the manifest only, so the user can be asked before anything is written.</summary>
    /// <exception cref="InvalidDataException">Not a plugin package.</exception>
    public static PluginManifest Read(string zipPath)
    {
        using var zip = ZipFile.OpenRead(zipPath);
        return ReadManifest(zip, out _);
    }

    /// <summary>Unpacks next to the final folder and swaps at the end: a failed installation leaves the old version in place.</summary>
    /// <returns>The installed plugin's folder.</returns>
    public static string Install(string zipPath, string userDirectory)
    {
        using var zip = ZipFile.OpenRead(zipPath);
        var manifest = ReadManifest(zip, out var prefix);
        Directory.CreateDirectory(userDirectory);
        RemoveLeftovers(userDirectory);

        var target = Path.Combine(userDirectory, manifest.Id);
        if (Directory.Exists(target) && !File.Exists(Path.Combine(target, PluginManifest.FileName)))
            throw new InvalidDataException(L.T($"Der Ordner {target} enthält schon etwas anderes. Bitte zuerst dort aufräumen.",
                $"The folder {target} already contains something else. Please clean it up first."));

        var staging = Path.Combine(userDirectory, ".install-" + Guid.NewGuid().ToString("N"));
        var previous = Path.Combine(userDirectory, ".old-" + Guid.NewGuid().ToString("N"));
        try
        {
            Extract(zip, prefix, staging);
            if (!File.Exists(Path.Combine(staging, manifest.Assembly))) throw new InvalidDataException(L.T($"{manifest.Assembly} fehlt im Paket.", $"{manifest.Assembly} is missing in the package."));
            if (Directory.Exists(target)) Directory.Move(target, previous);
            try { Directory.Move(staging, target); }
            catch when (Directory.Exists(previous)) { Directory.Move(previous, target); throw; }
        }
        finally
        {
            RemoveLeftovers(userDirectory);
        }
        return target;
    }

    /// <summary>Deletes a plugin the user installed. Bundled plugins belong to the program folder and can only be switched off.</summary>
    public static void Remove(PluginEntry entry, string userDirectory)
    {
        var parent = Path.GetDirectoryName(Path.GetFullPath(entry.Directory));
        if (entry.Bundled || !string.Equals(parent, Path.TrimEndingDirectorySeparator(Path.GetFullPath(userDirectory)), StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException(L.T("Nur selbst installierte Plugins lassen sich entfernen.", "Only plugins you installed yourself can be removed."));
        Directory.Delete(entry.Directory, recursive: true);
    }

    private static PluginManifest ReadManifest(ZipArchive zip, out string prefix)
    {
        var candidates = zip.Entries.Where(e => e.Name == PluginManifest.FileName && Normalize(e.FullName).Count(c => c == '/') <= 1).ToList();
        if (candidates.Count != 1) throw new InvalidDataException(L.T($"Das ist kein Paddock-Plugin: {PluginManifest.FileName} fehlt.",
            $"This is not a Paddock plugin: {PluginManifest.FileName} is missing."));
        prefix = Normalize(candidates[0].FullName)[..^PluginManifest.FileName.Length];
        if (candidates[0].Length > 64 * 1024) throw new InvalidDataException(L.T($"{PluginManifest.FileName} ist zu groß.", $"{PluginManifest.FileName} is too large."));
        using var reader = new StreamReader(candidates[0].Open());
        return PluginManifest.Parse(reader.ReadToEnd());
    }

    private static void Extract(ZipArchive zip, string prefix, string target)
    {
        if (zip.Entries.Count > MaxFiles) throw new InvalidDataException(L.T("Das Paket enthält zu viele Dateien.", "The package contains too many files."));
        var root = Path.GetFullPath(target) + Path.DirectorySeparatorChar;
        Directory.CreateDirectory(root);
        var left = MaxBytes;
        foreach (var entry in zip.Entries)
        {
            var name = Normalize(entry.FullName);
            if (!name.StartsWith(prefix, StringComparison.Ordinal) || name.EndsWith('/')) continue;
            name = name[prefix.Length..];
            var path = Path.GetFullPath(Path.Combine(root, name));
            // "../x", "C:\x" or "file:stream" must never leave the plugin's own folder.
            if (name.Contains(':') || !path.StartsWith(root, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException(L.T($"Ungültiger Pfad im Paket: {entry.FullName}", $"Invalid path in the package: {entry.FullName}"));
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            using var source = entry.Open();
            using var file = new FileStream(path, FileMode.CreateNew);
            // Count what is really written; the size in the zip directory can be forged.
            var buffer = new byte[81920];
            for (int read; (read = source.Read(buffer)) > 0;)
            {
                if ((left -= read) < 0) throw new InvalidDataException(L.T("Das Paket ist zu groß.", "The package is too large."));
                file.Write(buffer, 0, read);
            }
        }
    }

    private static string Normalize(string name) => name.Replace('\\', '/');

    private static void RemoveLeftovers(string userDirectory)
    {
        foreach (var dir in Directory.EnumerateDirectories(userDirectory, ".*").Where(d => Path.GetFileName(d) is var n && (n.StartsWith(".install-") || n.StartsWith(".old-"))).ToList())
        {
            try { Directory.Delete(dir, recursive: true); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { /* still open: next time */ }
        }
    }
}
