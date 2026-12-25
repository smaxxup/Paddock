using System.Net.Http;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;

namespace Paddock.Plugins;

/// <summary>
/// Entry point of a widget plugin. Paddock discovers every public non-abstract type implementing this
/// interface in DLLs under <c>%APPDATA%\Paddock\plugins\</c> (and <c>plugins\</c> next to Paddock.exe).
/// Plugins run inside Paddock with the user's rights – only install plugins you trust.
/// </summary>
public interface IWidgetPlugin
{
    /// <summary>Stable id stored in config.json, e.g. "homelab". Lowercase, no spaces.</summary>
    string Id { get; }

    /// <summary>Name shown in menus, e.g. "Homelab".</summary>
    string DisplayName { get; }

    string Description { get; }

    /// <summary>Settings a new widget starts with. Shown in the settings editor.</summary>
    JsonObject CreateDefaultSettings();

    /// <summary>
    /// Top-level setting names that hold secrets (a string, or an array of strings). Paddock encrypts them
    /// (DPAPI, current user) when saved; plain text typed into config.json is encrypted when the widget starts.
    /// </summary>
    IReadOnlyList<string> SecretSettings => [];

    /// <summary>Short help text shown above the settings editor.</summary>
    string SettingsHelp => "";

    /// <summary>Creates one widget instance. Called on the UI thread.</summary>
    IWidget Create(IWidgetContext context);

    /// <summary>True if <see cref="EditSettings"/> shows an own dialog; otherwise Paddock's JSON editor is used.</summary>
    bool HasSettingsDialog => false;

    /// <summary>
    /// Own settings dialog (only called when <see cref="HasSettingsDialog"/> is true). Return the new settings,
    /// or null when the user cancelled. Called on the UI thread with a copy of the current settings.
    /// </summary>
    JsonObject? EditSettings(JsonObject current, Window? owner) => null;
}

/// <summary>One widget instance living inside a paddock.</summary>
public interface IWidget : IDisposable
{
    /// <summary>The content shown in the paddock below its title bar.</summary>
    FrameworkElement View { get; }

    /// <summary>Settings were edited; apply them without recreating the widget if possible.</summary>
    void ApplySettings(JsonObject settings);

    /// <summary>
    /// True while a fullscreen game runs or the paddock is hidden. Stop polling and animations;
    /// resume (and refresh once) when it becomes false again.
    /// </summary>
    void SetPaused(bool paused) { }
}

public enum WidgetLevel { None, Ok, Warning, Critical }

/// <summary>One value a widget shows, e.g. "CPU 23 %" or "Druck 64 %".</summary>
/// <param name="Key">Stable id within the widget (survives restarts), e.g. the JSON path or the entity id.</param>
/// <param name="Label">Short name, e.g. "CPU".</param>
/// <param name="Text">The value as shown, with unit, e.g. "23 %".</param>
/// <param name="Level">Colour: ok (green), warning (yellow), critical (red) or none.</param>
/// <param name="Progress">0..1 for things with a progress bar (print job, disk), else null.</param>
public sealed record WidgetValue(string Key, string Label, string Text, WidgetLevel Level = WidgetLevel.None, double? Progress = null);

/// <summary>
/// Optional for <see cref="IWidget"/>: the values it currently shows, so they can appear elsewhere (Stream Deck keys).
/// Read on the UI thread about once a second; return quickly and don't start requests here.
/// </summary>
public interface IWidgetValues
{
    IReadOnlyList<WidgetValue> Values { get; }
}

/// <summary>Services Paddock provides to a widget.</summary>
public interface IWidgetContext
{
    /// <summary>Current settings (secrets are still encrypted; use <see cref="Unprotect"/>).</summary>
    JsonObject Settings { get; }

    /// <summary>Shared HttpClient (connection pooling, sensible timeouts). Don't dispose it.</summary>
    HttpClient Http { get; }

    Dispatcher Dispatcher { get; }

    /// <summary>Per-widget folder for caches.</summary>
    string DataDirectory { get; }

    IWidgetTheme Theme { get; }

    /// <summary>Decrypts a secret setting value (returns plain values unchanged).</summary>
    string? Unprotect(string? value);

    /// <summary>Stores updated settings (e.g. a checked to-do item) in config.json.</summary>
    void SaveSettings(JsonObject settings);

    void Log(string message);

    /// <summary>Windows notification from the tray icon.</summary>
    void Notify(string title, string text);

    /// <summary>Opens a file, folder or URL with the default handler.</summary>
    void Open(string target);

    /// <summary>Replaces environment variables and folder names like {Documents} or {Downloads} in a path (since 1.1).</summary>
    string ExpandPath(string path) => Environment.ExpandEnvironmentVariables(path);

    /// <summary>
    /// Loads the icon of a file or folder in the background and calls <paramref name="deliver"/> on the UI thread;
    /// not called if there is none (since 1.1).
    /// </summary>
    void RequestIcon(string path, int sizePx, Action<ImageSource> deliver) { }
}

public interface IWidgetTheme
{
    Brush Foreground { get; }
    Brush Accent { get; }
    Brush Ok { get; }
    Brush Warning { get; }
    Brush Critical { get; }
    Brush Muted { get; }
}
