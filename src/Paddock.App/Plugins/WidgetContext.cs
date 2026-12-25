using System.Net.Http;
using System.Text.Json.Nodes;
using System.Windows.Media;
using System.Windows.Threading;
using Paddock.App.Infrastructure;
using Paddock.App.Interop;
using Paddock.Plugins;

namespace Paddock.App.Plugins;

internal sealed class WidgetContext(
    string pluginId,
    JsonObject settings,
    string dataDirectory,
    IWidgetTheme theme,
    Action<JsonObject> save,
    Action<string, string> notify) : IWidgetContext
{
    public static readonly HttpClient SharedHttp = new(new SocketsHttpHandler
    {
        PooledConnectionLifetime = TimeSpan.FromMinutes(5),
        ConnectTimeout = TimeSpan.FromSeconds(10),
    })
    {
        Timeout = TimeSpan.FromSeconds(30),
        DefaultRequestHeaders = { { "User-Agent", "Paddock/0.1 (+desktop widget)" } },
    };

    public JsonObject Settings { get; private set; } = settings;
    public HttpClient Http => SharedHttp;
    public Dispatcher Dispatcher { get; } = Dispatcher.CurrentDispatcher;
    public string DataDirectory { get; } = dataDirectory;
    public IWidgetTheme Theme { get; } = theme;

    public string? Unprotect(string? value) => Secrets.Unprotect(value);

    public void SaveSettings(JsonObject newSettings)
    {
        Settings = newSettings;
        Dispatcher.BeginInvoke(() => save(newSettings));
    }

    public void Log(string message) => Infrastructure.Log.Info($"[{pluginId}] {message}");
    public void Notify(string title, string text) => Dispatcher.BeginInvoke(() => notify(title, text));
    public void Open(string target) => Dispatcher.BeginInvoke(() => Shell.Open(target));

    public string ExpandPath(string path) => Core.PathExpander.Expand(path);
    public void RequestIcon(string path, int sizePx, Action<ImageSource> deliver) =>
        IconCache.Request(path, sizePx, DateTime.MinValue, image => { if (image is not null) deliver(image); }, lowPriority: true);

    internal void Replace(JsonObject newSettings) => Settings = newSettings;
}

internal sealed class WidgetTheme(Brush foreground, Brush accent, Brush muted) : IWidgetTheme
{
    public Brush Foreground { get; } = foreground;
    public Brush Accent { get; } = accent;
    public Brush Ok { get; } = Theme.Brush("#FF2FBF71", "#FF00FF00");
    public Brush Warning { get; } = Theme.Brush("#FFE8A800", "#FFFFFF00");
    public Brush Critical { get; } = Theme.Brush("#FFF04848", "#FFFF0000");
    public Brush Muted { get; } = muted;
}
