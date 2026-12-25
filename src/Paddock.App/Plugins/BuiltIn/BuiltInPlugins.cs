using Paddock.Plugins;

namespace Paddock.App.Plugins.BuiltIn;

/// <summary>The two widgets inside Paddock itself: small, local, no third-party service. All others live in plugins/.</summary>
internal static class BuiltInPlugins
{
    public static IEnumerable<IWidgetPlugin> Create() =>
    [
        new TasksPlugin(),
        new RecentPlugin(),
    ];
}
