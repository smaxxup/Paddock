using System.Text.Json.Nodes;
using Paddock.Plugins;

namespace Paddock.SamplePlugin;

/// <summary>
/// Describes the widget to Paddock and creates one <see cref="ClockWidget"/> per paddock that shows it.
/// Paddock finds this class because it is public, not abstract and has a parameterless constructor.
/// </summary>
public sealed class ClockPlugin : IWidgetPlugin
{
    internal const string DefaultFormat = "HH:mm:ss";

    // Stored in config.json as "pluginId": never change it once people use the plugin.
    public string Id => "clock";
    public string DisplayName => "Clock";
    public string Description => "Shows the current time and date.";
    public string SettingsHelp => "format: .NET time format, e.g. HH:mm or HH:mm:ss. showDate: true/false.";

    // List every setting, so users see in the editor what they can change.
    public JsonObject CreateDefaultSettings() => new()
    {
        ["format"] = DefaultFormat,
        ["showDate"] = true,
    };

    public IWidget Create(IWidgetContext context) => new ClockWidget(context);
}
