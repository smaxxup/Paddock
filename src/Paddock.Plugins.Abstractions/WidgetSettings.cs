using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace Paddock.Plugins;

/// <summary>Converts between a plugin's own settings class and the JSON stored in config.json (since 1.1).</summary>
public static class WidgetSettings
{
    /// <summary>The format of config.json: camelCase names, enums as text, no null values.</summary>
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter() },
    };

    /// <summary>Missing settings keep the default values of <typeparamref name="T"/>.</summary>
    /// <exception cref="JsonException">A value has the wrong type, e.g. after editing config.json by hand.</exception>
    public static T Read<T>(JsonObject? settings) where T : new() => settings is null ? new T() : settings.Deserialize<T>(Options) ?? new T();

    public static JsonObject Write<T>(T value) => JsonSerializer.SerializeToNode(value, Options)!.AsObject();

    /// <summary>
    /// Decrypts a secret setting outside a widget, e.g. in the settings dialog. Plain values are returned unchanged;
    /// null if it was encrypted by another Windows user or on another PC.
    /// </summary>
    public static string? Unprotect(string? value) => Secrets.Unprotect(value);
}
