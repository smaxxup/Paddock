using System.Reflection;
using System.Runtime.Loader;
using Paddock.App.Infrastructure;
using Paddock.Core.Model;
using Paddock.Core.Plugins;
using Paddock.Plugins;

namespace Paddock.App.Plugins;

/// <summary>
/// The widget types that can be used right now: the two built into Paddock, active plugins with a manifest, and DLLs
/// without one. A plugin's code is loaded only once it is active. Each plugin gets its own AssemblyLoadContext so its
/// dependencies don't clash with Paddock's; the abstractions assembly is always shared so the interfaces match.
/// </summary>
internal sealed class PluginRegistry(string bundledDirectory, string userDirectory)
{
    public static readonly Version ApiVersion = typeof(IWidgetPlugin).Assembly.GetName().Version!;

    private sealed record Loaded(string Directory, Version Version, IReadOnlyList<IWidgetPlugin> Widgets);

    private readonly Dictionary<string, IWidgetPlugin> _widgets = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<IWidgetPlugin> _permanent = [];
    private readonly Dictionary<string, Loaded> _loaded = new(StringComparer.OrdinalIgnoreCase); // code stays loaded until Paddock exits
    private readonly Dictionary<string, string> _loadErrors = new(StringComparer.OrdinalIgnoreCase);
    private bool _looseLoaded;

    public string UserDirectory => userDirectory;
    public IReadOnlyCollection<IWidgetPlugin> All => _widgets.Values;
    public IReadOnlyList<PluginEntry> Catalog { get; private set; } = [];

    public IWidgetPlugin? Find(string? id) => id is not null && _widgets.TryGetValue(id, out var p) ? p : null;

    public void AddBuiltIn(IEnumerable<IWidgetPlugin> plugins) => _permanent.AddRange(plugins);

    /// <summary>Reads the plugin folders again and loads or drops plugins according to the settings.</summary>
    public void Refresh(AppConfig config)
    {
        if (!_looseLoaded)
        {
            _looseLoaded = true;
            foreach (var dll in new[] { userDirectory, bundledDirectory }.SelectMany(PluginCatalog.LooseAssemblies)) LoadLoose(dll);
        }
        Catalog = PluginCatalog.Scan(bundledDirectory, userDirectory, ApiVersion);
        _widgets.Clear();
        foreach (var plugin in _permanent) Register(plugin);
        var used = UsedWidgets(config);
        foreach (var entry in Catalog.Where(e => PluginCatalog.IsActive(e, config.Settings.Plugins, used)))
            foreach (var widget in Load(entry)) Register(widget);
    }

    public static HashSet<string> UsedWidgets(AppConfig config) =>
        config.Paddocks.Where(f => f.Kind == PaddockKind.Plugin).Select(f => f.PluginId).OfType<string>().ToHashSet(StringComparer.OrdinalIgnoreCase);

    public bool IsActive(PluginEntry entry, AppConfig config) => PluginCatalog.IsActive(entry, config.Settings.Plugins, UsedWidgets(config));

    /// <summary>What is wrong with a plugin, for the settings page; null if all is well.</summary>
    public string? ProblemOf(PluginEntry entry) =>
        entry.Problem ?? (_loadErrors.TryGetValue(entry.Id, out var error) ? L.T($"Konnte nicht geladen werden: {error}", $"Could not be loaded: {error}")
            : NeedsRestart(entry) ? L.T("Die neue Version läuft nach dem nächsten Start von Paddock.", "The new version runs after the next start of Paddock.") : null);

    /// <summary>.NET cannot swap code that is already loaded.</summary>
    private bool NeedsRestart(PluginEntry entry) =>
        _loaded.TryGetValue(entry.Id, out var loaded) && (loaded.Version != entry.Manifest?.Version || loaded.Directory != entry.Directory);

    /// <summary>Tells the user in the paddock itself why its widget is missing.</summary>
    public string MissingText(string? widgetId)
    {
        var entry = Catalog.FirstOrDefault(e => e.Manifest?.Widgets.Contains(widgetId ?? "", StringComparer.OrdinalIgnoreCase) == true);
        if (entry is null) return L.T($"Plugin \"{widgetId}\" ist nicht installiert.\nEinstellungen → Plugins → Plugin installieren …",
            $"Plugin \"{widgetId}\" is not installed.\nSettings → Plugins → Install plugin …");
        return ProblemOf(entry) is { } problem ? $"{entry.Name}: {problem}" : L.T($"{entry.Name} ist ausgeschaltet.\nEinschalten: Einstellungen → Plugins",
            $"{entry.Name} is switched off.\nTo switch it on: Settings → Plugins");
    }

    private void Register(IWidgetPlugin plugin)
    {
        if (!_widgets.TryAdd(plugin.Id, plugin))
            Log.Warn(L.T($"Plugin-ID \"{plugin.Id}\" doppelt; {plugin.GetType().FullName} wird ignoriert.",
                $"Duplicate plugin id \"{plugin.Id}\"; {plugin.GetType().FullName} is ignored."));
    }

    private IReadOnlyList<IWidgetPlugin> Load(PluginEntry entry)
    {
        if (_loaded.TryGetValue(entry.Id, out var known)) return known.Widgets;
        if (_loadErrors.ContainsKey(entry.Id)) return []; // would fail again; the settings page shows the reason
        var manifest = entry.Manifest!;
        try
        {
            var path = Path.Combine(entry.Directory, manifest.Assembly);
            // From memory: the files stay unlocked, so the plugin can be updated or removed while Paddock runs.
            var widgets = CreateWidgets(new PluginLoadContext(path, fromMemory: true).Load(path));
            if (widgets.Count == 0) throw new InvalidDataException(L.T($"{manifest.Assembly} enthält kein Widget.", $"{manifest.Assembly} contains no widget."));
            _loaded[entry.Id] = new Loaded(entry.Directory, manifest.Version, widgets);
            Log.Info(L.T($"Plugin geladen: {manifest.Id} {manifest.Version}{(entry.Bundled ? "" : " (selbst installiert)")}",
                $"Plugin loaded: {manifest.Id} {manifest.Version}{(entry.Bundled ? "" : " (installed by user)")}"));
            return widgets;
        }
        catch (Exception ex)
        {
            // Whatever a foreign DLL does wrong, it must not keep Paddock from starting.
            _loadErrors[entry.Id] = ex.Message;
            Log.Warn(L.T($"Plugin {manifest.Id} nicht geladen: {ex.Message}", $"Plugin {manifest.Id} not loaded: {ex.Message}"));
            return [];
        }
    }

    /// <summary>The user replaced or removed a plugin: forget an earlier failure.</summary>
    public void ForgetError(string id) => _loadErrors.Remove(id);

    private void LoadLoose(string dll)
    {
        if (Path.GetFileName(dll).Equals("Paddock.Plugins.Abstractions.dll", StringComparison.OrdinalIgnoreCase)) return;
        try
        {
            var widgets = CreateWidgets(new PluginLoadContext(dll, fromMemory: false).Load(dll));
            _permanent.AddRange(widgets);
            if (widgets.Count > 0) Log.Info(L.T($"Plugin geladen: {Path.GetFileName(dll)} ({widgets.Count} Widget-Typ(en))",
                $"Plugin loaded: {Path.GetFileName(dll)} ({widgets.Count} widget type(s))"));
        }
        catch (Exception ex)
        {
            // Not a plugin (e.g. a native dependency), a missing dependency, built for another API version, an error in its constructor, ...
            Log.Warn(L.T($"Plugin {dll} nicht geladen: {ex.Message}", $"Plugin {dll} not loaded: {ex.Message}"));
        }
    }

    private static List<IWidgetPlugin> CreateWidgets(Assembly assembly) =>
        SafeTypes(assembly).Where(t => typeof(IWidgetPlugin).IsAssignableFrom(t) && t is { IsAbstract: false, IsInterface: false })
            .Select(Activator.CreateInstance).OfType<IWidgetPlugin>().ToList();

    private static IEnumerable<Type> SafeTypes(Assembly assembly)
    {
        try { return assembly.GetExportedTypes(); }
        catch (ReflectionTypeLoadException ex) { return ex.Types.OfType<Type>(); }
    }

    private sealed class PluginLoadContext(string mainAssembly, bool fromMemory) : AssemblyLoadContext(Path.GetFileNameWithoutExtension(mainAssembly))
    {
        private readonly AssemblyDependencyResolver _resolver = new(mainAssembly);

        public Assembly Load(string path)
        {
            if (!fromMemory) return LoadFromAssemblyPath(path);
            using var code = new MemoryStream(File.ReadAllBytes(path));
            var symbols = Path.ChangeExtension(path, ".pdb");
            if (!File.Exists(symbols)) return LoadFromStream(code);
            using var pdb = new MemoryStream(File.ReadAllBytes(symbols)); // line numbers in the log, breakpoints
            return LoadFromStream(code, pdb);
        }

        protected override Assembly? Load(AssemblyName name)
        {
            if (name.Name == typeof(IWidgetPlugin).Assembly.GetName().Name) return null; // shared with the host
            var path = _resolver.ResolveAssemblyToPath(name);
            return path is null ? null : Load(path);
        }

        protected override IntPtr LoadUnmanagedDll(string name)
        {
            var path = _resolver.ResolveUnmanagedDllToPath(name);
            return path is null ? IntPtr.Zero : LoadUnmanagedDllFromPath(path);
        }
    }
}
