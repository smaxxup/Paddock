using System.Text.Json.Nodes;
using System.Windows;
using Paddock.Plugins;

namespace Paddock.Widgets;

/// <summary>Ping/HTTP/TCP checks, CPU/RAM and notes – the original widget, now a plugin.</summary>
public sealed class HomelabPlugin : IWidgetPlugin
{
    public string Id => "homelab";
    public string DisplayName => "Homelab";
    public string Description => L.T("Erreichbarkeit von Servern (Ping/HTTP/TCP), CPU/RAM und Notizen.", "Reachability of servers (ping/HTTP/TCP), CPU/RAM and notes.");

    public JsonObject CreateDefaultSettings() => WidgetSettings.Write(new HomelabConfig
    {
        Targets = [new ProbeTarget { Name = "Router", Kind = ProbeKind.Ping, Address = "192.168.1.1" }],
    });

    public IWidget Create(IWidgetContext context) => new Widget(WidgetSettings.Read<HomelabConfig>(context.Settings));

    public bool HasSettingsDialog => true;

    public JsonObject? EditSettings(JsonObject current, Window? owner)
    {
        var editor = new HomelabEditorWindow(WidgetSettings.Read<HomelabConfig>(current)) { Owner = owner };
        return editor.ShowDialog() == true && editor.Result is not null ? WidgetSettings.Write(editor.Result) : null;
    }

    private sealed class Widget : IWidget, IWidgetValues
    {
        private readonly HomelabViewModel _vm;

        public Widget(HomelabConfig config)
        {
            _vm = new HomelabViewModel(config);
            View = new HomelabView { DataContext = _vm };
        }

        public FrameworkElement View { get; }

        public IReadOnlyList<WidgetValue> Values =>
        [
            .. _vm.Targets.Select(t => new WidgetValue("target:" + t.Target.Address, t.Name, t.State switch
            {
                ProbeState.Up => "online",
                ProbeState.Slow => L.T("langsam", "slow"),
                ProbeState.Down => "offline",
                _ => "…",
            }, t.State switch
            {
                ProbeState.Up => WidgetLevel.Ok,
                ProbeState.Slow => WidgetLevel.Warning,
                ProbeState.Down => WidgetLevel.Critical,
                _ => WidgetLevel.None,
            })),
            .. _vm.ShowStats ? new[] { new WidgetValue("cpu", "CPU", _vm.Cpu), new WidgetValue("ram", "RAM", _vm.Ram) } : [],
        ];
        public void ApplySettings(JsonObject settings) => _vm.Apply(WidgetSettings.Read<HomelabConfig>(settings));
        public void SetPaused(bool paused) => _vm.SetPaused(paused);
        public void Dispose() => _vm.Dispose();
    }
}
