namespace Paddock.Core.Plugins;

/// <param name="Manifest">Null if plugin.json could not be read; <paramref name="Problem"/> then says why.</param>
/// <param name="Bundled">Came with Paddock; false for plugins the user installed.</param>
/// <param name="Problem">Why it cannot be used, or null.</param>
public sealed record PluginEntry(string Directory, PluginManifest? Manifest, bool Bundled, string? Problem)
{
    public string Id => Manifest?.Id ?? Path.GetFileName(Directory);
    public string Name => Manifest?.Name ?? Path.GetFileName(Directory);
}

/// <summary>Finds the plugins on disk and decides which ones run. Reads manifests only; loading code is the app's job.</summary>
public static class PluginCatalog
{
    /// <summary>All plugins with a manifest, one entry per id: the newest version that runs here.</summary>
    public static List<PluginEntry> Scan(string bundledDirectory, string userDirectory, Version hostApi) =>
        Read(bundledDirectory, bundled: true, hostApi).Concat(Read(userDirectory, bundled: false, hostApi))
            .GroupBy(e => e.Id, StringComparer.OrdinalIgnoreCase)
            .Select(g => g.OrderBy(e => e.Problem is not null).ThenByDescending(e => e.Manifest?.Version).ThenByDescending(e => e.Bundled).First())
            .OrderBy(e => e.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();

    private static IEnumerable<PluginEntry> Read(string root, bool bundled, Version hostApi)
    {
        foreach (var dir in PluginDirectories(root))
        {
            if (!File.Exists(Path.Combine(dir, PluginManifest.FileName))) continue; // see LooseAssemblies
            PluginEntry entry;
            try
            {
                var manifest = PluginManifest.Load(dir);
                var problem = !manifest.RunsOn(hostApi) ? L.T($"Braucht eine andere Paddock-Version (Plugin-Schnittstelle {manifest.Api}, hier {hostApi.ToString(2)}).",
                    $"Needs a different Paddock version (plugin API {manifest.Api}, here {hostApi.ToString(2)}).")
                    : !File.Exists(Path.Combine(dir, manifest.Assembly)) ? L.T($"{manifest.Assembly} fehlt.", $"{manifest.Assembly} is missing.")
                    : null;
                entry = new PluginEntry(dir, manifest, bundled, problem);
            }
            catch (Exception ex) when (ex is InvalidDataException or IOException or UnauthorizedAccessException)
            {
                entry = new PluginEntry(dir, null, bundled, ex.Message);
            }
            yield return entry;
        }
    }

    /// <summary>DLLs copied into a plugin folder without a manifest: always on, as before manifests existed.</summary>
    public static IEnumerable<string> LooseAssemblies(string root)
    {
        if (!Directory.Exists(root)) return [];
        return Directory.EnumerateFiles(root, "*.dll")
            .Concat(PluginDirectories(root).Where(d => !File.Exists(Path.Combine(d, PluginManifest.FileName)))
                .SelectMany(d => Directory.EnumerateFiles(d, "*.dll", SearchOption.AllDirectories)));
    }

    /// <summary>Folders starting with a dot are unfinished installations (<see cref="PluginPackage"/>).</summary>
    private static IEnumerable<string> PluginDirectories(string root) =>
        Directory.Exists(root) ? Directory.EnumerateDirectories(root).Where(d => !Path.GetFileName(d).StartsWith('.')) : [];

    /// <summary>
    /// The user's switch decides. Without one, plugins the user installed are on, and bundled ones are on once a paddock
    /// uses them: an update, a restored backup or an imported config never ends in empty widgets.
    /// </summary>
    public static bool IsActive(PluginEntry entry, IReadOnlyDictionary<string, bool> switches, IReadOnlySet<string> usedWidgets) =>
        entry is { Manifest: { } manifest, Problem: null }
        && (switches.TryGetValue(manifest.Id, out var on) ? on : !entry.Bundled || manifest.Widgets.Any(usedWidgets.Contains));
}
