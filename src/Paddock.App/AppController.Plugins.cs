using System.Windows;
using Paddock.App.Infrastructure;
using Paddock.App.Plugins;
using Paddock.App.Plugins.BuiltIn;
using Paddock.Core.Plugins;

namespace Paddock.App;

/// <summary>Installing, removing and switching plugins (settings page "Plugins").</summary>
internal sealed partial class AppController
{
    private PluginRegistry CreatePluginRegistry()
    {
        var registry = new PluginRegistry(Path.Combine(AppContext.BaseDirectory, "plugins"), Path.Combine(_options.ConfigDirectory, "plugins"));
        registry.AddBuiltIn(BuiltInPlugins.Create());
        return registry;
    }

    /// <summary>Applies changed switches or files: only widgets that appear or disappear are touched, all others keep running.</summary>
    private void RefreshPlugins()
    {
        _plugins.Refresh(_config);
        foreach (var vm in _windows.Values.Select(w => w.ViewModel).Where(v => v.IsPlugin))
        {
            var available = _plugins.Find(vm.Config.PluginId) is not null;
            if (!available || vm.Widget is null) AttachPlugin(vm);
        }
        if (_tray is not null) BuildTray();
    }

    internal IReadOnlyList<PluginRow> PluginRows()
    {
        var rows = new List<PluginRow>();
        foreach (var entry in _plugins.Catalog)
        {
            var paddocks = _config.Paddocks.Where(f => f.PluginId is { } id && entry.Manifest?.Widgets.Contains(id, StringComparer.OrdinalIgnoreCase) == true)
                .Select(f => f.Title).ToList();
            rows.Add(new PluginRow(entry, _plugins.IsActive(entry, _config), _plugins.ProblemOf(entry), paddocks));
        }
        return rows;
    }

    /// <returns>The installed plugin's id, or null.</returns>
    private string? InstallPlugin(Window owner)
    {
        var dialog = new Microsoft.Win32.OpenFileDialog { Title = L.T("Plugin installieren", "Install plugin"), Filter = L.T("Paddock-Plugin (*.zip)|*.zip", "Paddock plugin (*.zip)|*.zip") };
        if (dialog.ShowDialog(owner) != true) return null;
        try
        {
            var manifest = PluginPackage.Read(dialog.FileName);
            if (!manifest.RunsOn(PluginRegistry.ApiVersion))
                throw new InvalidDataException(L.T($"{manifest.Name} braucht eine andere Paddock-Version (Plugin-Schnittstelle {manifest.Api}, hier {PluginRegistry.ApiVersion.ToString(2)}).",
                    $"{manifest.Name} needs a different Paddock version (plugin API {manifest.Api}, here {PluginRegistry.ApiVersion.ToString(2)})."));
            var known = _plugins.Catalog.FirstOrDefault(e => e.Id == manifest.Id)?.Manifest;
            var text = L.T($"{manifest.Name} {manifest.Version}{(manifest.Author.Length > 0 ? $" von {manifest.Author}" : "")} installieren?\n\n{manifest.Description}\n\n",
                $"Install {manifest.Name} {manifest.Version}{(manifest.Author.Length > 0 ? $" by {manifest.Author}" : "")}?\n\n{manifest.Description}\n\n") +
                       (known is null ? "" : L.T($"Vorhanden ist Version {known.Version}.\n\n", $"Version {known.Version} is already there.\n\n")) +
                       L.T("Plugins laufen mit deinen vollen Benutzerrechten: Sie können Dateien lesen und ändern und ins Internet. Installiere nur Plugins, deren Herkunft du vertraust.",
                           "Plugins run with your full user rights: they can read and change files and access the internet. Only install plugins from sources you trust.");
            if (MessageBox.Show(owner, text, L.T("Plugin installieren", "Install plugin"), MessageBoxButton.OKCancel, MessageBoxImage.Warning, MessageBoxResult.Cancel) != MessageBoxResult.OK) return null;
            PluginPackage.Install(dialog.FileName, _plugins.UserDirectory);
            Log.Info(L.T($"Plugin installiert: {manifest.Id} {manifest.Version}", $"Plugin installed: {manifest.Id} {manifest.Version}"));
            _config.Settings.Plugins[manifest.Id] = true;
            PluginFilesChanged(manifest.Id);
            return manifest.Id;
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException or UnauthorizedAccessException)
        {
            Log.Warn(L.T($"Plugin {dialog.FileName} nicht installiert: {ex.Message}", $"Plugin {dialog.FileName} not installed: {ex.Message}"));
            MessageBox.Show(owner, L.T($"Das Plugin wurde nicht installiert.\n\n{ex.Message}", $"The plugin was not installed.\n\n{ex.Message}"), L.T("Plugin installieren", "Install plugin"), MessageBoxButton.OK, MessageBoxImage.Warning);
            return null;
        }
    }

    /// <returns>True if the plugin was removed.</returns>
    private bool RemovePlugin(PluginEntry entry, Window owner)
    {
        var text = L.T($"{entry.Name} entfernen?\n\nPaddocks mit diesem Widget und ihre Einstellungen bleiben erhalten; installierst du das Plugin wieder, laufen sie weiter.",
            $"Remove {entry.Name}?\n\nPaddocks with this widget and their settings are kept; if you install the plugin again, they continue to work.");
        if (MessageBox.Show(owner, text, L.T("Plugin entfernen", "Remove plugin"), MessageBoxButton.OKCancel, MessageBoxImage.Question) != MessageBoxResult.OK) return false;
        try
        {
            PluginPackage.Remove(entry, _plugins.UserDirectory);
            Log.Info(L.T($"Plugin entfernt: {entry.Id}", $"Plugin removed: {entry.Id}"));
            _config.Settings.Plugins.Remove(entry.Id); // a bundled version of it goes back to its default
            PluginFilesChanged(entry.Id);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            Log.Warn(L.T($"Plugin {entry.Id} nicht entfernt: {ex.Message}", $"Plugin {entry.Id} not removed: {ex.Message}"));
            MessageBox.Show(owner, L.T($"Das Plugin konnte nicht entfernt werden.\n\n{ex.Message}", $"The plugin could not be removed.\n\n{ex.Message}"), L.T("Plugin entfernen", "Remove plugin"), MessageBoxButton.OK, MessageBoxImage.Warning);
            return false;
        }
    }

    private void PluginFilesChanged(string id)
    {
        _plugins.ForgetError(id);
        RefreshPlugins();
        SaveSoon();
    }
}

/// <summary>One line on the settings page.</summary>
/// <param name="Paddocks">Titles of the paddocks that use it.</param>
internal sealed record PluginRow(PluginEntry Entry, bool Active, string? Problem, IReadOnlyList<string> Paddocks);
