using System.Text.Json;
using System.Text.RegularExpressions;

namespace Paddock.Core.Plugins;

/// <summary>
/// plugin.json in a plugin's folder. It describes the plugin without running any of its code, so Paddock can list
/// plugins that are switched off and refuse ones that need a newer Paddock.
/// </summary>
/// <param name="Id">Stable id and folder name, e.g. "bambu".</param>
/// <param name="Api">Version of Paddock.Plugins.Abstractions the plugin was built for.</param>
/// <param name="Assembly">File name of the plugin's DLL.</param>
/// <param name="Widgets">Ids of the widget types it provides (default: just <paramref name="Id"/>).</param>
public sealed partial record PluginManifest(
    string Id, string Name, string Description, string Author, Version Version, Version Api, string Assembly, IReadOnlyList<string> Widgets)
{
    public const string FileName = "plugin.json";
    private const int MaxLength = 64 * 1024;

    // Used as a folder name: letters, digits and single separators only, no reserved Windows device names.
    [GeneratedRegex(@"^(?!(con|prn|aux|nul|com\d|lpt\d)$)[a-z0-9]+([._-][a-z0-9]+)*$")]
    private static partial Regex IdRegex();

    private sealed record Raw(string? Id, string? Name, string? Description, string? Author, string? Version, string? Api, string? Assembly, List<string>? Widgets,
        Dictionary<string, RawText?>? Translations);

    /// <summary>"translations": { "de": { "name": …, "description": … } }; what is missing there falls back to the text outside.</summary>
    private sealed record RawText(string? Name, string? Description);

    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web) { ReadCommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };

    public static PluginManifest Load(string directory)
    {
        var file = new FileInfo(Path.Combine(directory, FileName));
        return file.Length > MaxLength ? throw new InvalidDataException(L.T($"{FileName} ist zu groß.", $"{FileName} is too large.")) : Parse(File.ReadAllText(file.FullName));
    }

    /// <exception cref="InvalidDataException">The text is not a usable manifest; the message says why.</exception>
    public static PluginManifest Parse(string json)
    {
        Raw raw;
        try { raw = JsonSerializer.Deserialize<Raw>(json, Options) ?? throw new InvalidDataException(L.T($"{FileName} ist leer.", $"{FileName} is empty.")); }
        catch (JsonException ex) { throw new InvalidDataException(L.T($"{FileName} ist kein gültiges JSON: {ex.Message}", $"{FileName} is not valid JSON: {ex.Message}"), ex); }

        if (raw.Id is not { Length: > 0 and <= 64 } id || !IdRegex().IsMatch(id))
            throw new InvalidDataException(L.T($"{FileName}: \"id\" fehlt oder ist ungültig (nur Kleinbuchstaben, Ziffern, Punkt und Bindestrich).",
                $"{FileName}: \"id\" is missing or invalid (only lowercase letters, digits, dots and hyphens)."));
        if (!Version.TryParse(raw.Version, out var version)) throw new InvalidDataException(L.T($"{FileName}: \"version\" fehlt oder ist ungültig (z. B. 1.0.0).", $"{FileName}: \"version\" is missing or invalid (e.g. 1.0.0)."));
        if (!Version.TryParse(raw.Api, out var api)) throw new InvalidDataException(L.T($"{FileName}: \"api\" fehlt oder ist ungültig (z. B. 1.1).", $"{FileName}: \"api\" is missing or invalid (e.g. 1.1)."));
        if (raw.Assembly is not { Length: > 4 } dll || dll.IndexOfAny(['/', '\\', ':']) >= 0 || !dll.EndsWith(".dll", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException(L.T($"{FileName}: \"assembly\" muss der Name einer DLL im Plugin-Ordner sein.",
                $"{FileName}: \"assembly\" must be the name of a DLL in the plugin folder."));
        var local = raw.Translations?.GetValueOrDefault(L.IsGerman ? "de" : "en");
        var name = string.IsNullOrWhiteSpace(local?.Name) ? raw.Name : local.Name;
        var description = string.IsNullOrWhiteSpace(local?.Description) ? raw.Description : local.Description;
        return new PluginManifest(id, string.IsNullOrWhiteSpace(name) ? id : name.Trim(), description?.Trim() ?? "", raw.Author?.Trim() ?? "",
            version, api, dll, raw.Widgets is { Count: > 0 } widgets ? widgets : [id]);
    }

    /// <summary>New API members only raise the minor version, so an older plugin keeps working; a newer one may call what is missing here.</summary>
    public bool RunsOn(Version host) => Api.Major == host.Major && Api.Minor <= host.Minor;
}
