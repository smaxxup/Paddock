using System.Runtime.InteropServices;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using Paddock.Plugins;

namespace Paddock.Widgets;

/// <summary>
/// Home Assistant entities: sensors live (WebSocket subscription, no polling), lights/switches/scenes operable
/// with a click, dimmable lights with the mouse wheel.
/// </summary>
public sealed class HomeAssistantPlugin : IWidgetPlugin
{
    public string Id => "homeassistant";
    public string DisplayName => "Home Assistant";
    public string Description => L.T("Sensoren live anzeigen, Lichter, Schalter und Szenen per Klick bedienen.",
        "Live sensor values; control lights, switches and scenes with a click.");
    public IReadOnlyList<string> SecretSettings => ["token"];
    public bool HasSettingsDialog => true;

    public JsonObject CreateDefaultSettings() => WidgetSettings.Write(new HomeAssistantConfig());

    public IWidget Create(IWidgetContext context) => new Widget(context);

    public JsonObject? EditSettings(JsonObject current, Window? owner)
    {
        var dialog = new HomeAssistantSettingsWindow(current) { Owner = owner };
        return dialog.ShowDialog() == true ? dialog.Result : null;
    }

    private sealed class Widget : IWidget, IWidgetValues
    {
        private readonly IWidgetContext _context;
        private readonly StackPanel _list = new() { Margin = new Thickness(10, 4, 10, 4) };
        private readonly TextBlock _status = new() { FontSize = 10, Margin = new Thickness(10, 2, 10, 8), TextWrapping = TextWrapping.Wrap };
        private readonly Dictionary<string, HaEntity> _states = [];
        private readonly Dictionary<string, DateTime> _pending = [];
        private readonly DispatcherTimer _pendingTimeout = new() { Interval = TimeSpan.FromSeconds(5) };
        private HomeAssistantConfig _config;
        private HaAreas _areas = HaAreas.Empty;
        private HomeAssistantClient? _client;
        private CancellationTokenSource _cts = new();
        private bool _paused, _loaded, _renderQueued;

        public Widget(IWidgetContext context)
        {
            _context = context;
            _config = WidgetSettings.Read<HomeAssistantConfig>(context.Settings);
            _status.Foreground = context.Theme.Muted;
            var root = new DockPanel();
            DockPanel.SetDock(_status, Dock.Bottom);
            root.Children.Add(_status);
            root.Children.Add(new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = _list });
            View = root;
            _pendingTimeout.Tick += (_, _) => { _pendingTimeout.Stop(); _pending.Clear(); Render(); };
            Start();
        }

        public FrameworkElement View { get; }

        public IReadOnlyList<WidgetValue> Values => _config.Entities.Select(id => _states.TryGetValue(id, out var e)
            ? new WidgetValue(id, e.Name, HomeAssistant.FormatState(e), e.IsUnavailable ? WidgetLevel.Warning
                : HomeAssistant.ControlFor(e) == HaControl.Toggle && HomeAssistant.IsOn(e) ? WidgetLevel.Ok : WidgetLevel.None)
            : new WidgetValue(id, id, "–")).ToList();

        public void ApplySettings(JsonObject settings)
        {
            _config = WidgetSettings.Read<HomeAssistantConfig>(settings);
            Start();
        }

        public void SetPaused(bool paused)
        {
            if (_paused == paused) return;
            _paused = paused;
            Start();
        }

        public void Dispose()
        {
            _cts.Cancel();
            _pendingTimeout.Stop();
        }

        // --- connection -----------------------------------------------------------------------------------

        private void Start()
        {
            _cts.Cancel();
            _cts = new CancellationTokenSource();
            _client = null;
            _states.Clear();
            _loaded = false;
            Render();
            if (_paused) { SetStatus(L.T("Pausiert", "Paused")); return; }
            if (string.IsNullOrWhiteSpace(_config.Url) || string.IsNullOrWhiteSpace(_config.Token))
            {
                SetStatus(L.T("Rechtsklick auf den Titel → Widget bearbeiten: Adresse und Token eintragen, Entitäten auswählen.",
                    "Right-click the title → Edit widget: enter address and token, select entities."));
                return;
            }
            if (_config.Entities.Count == 0)
            {
                SetStatus(L.T("Noch keine Entitäten ausgewählt – Rechtsklick auf den Titel → Widget bearbeiten.",
                    "No entities selected yet – right-click the title → Edit widget."));
                return;
            }
            var config = _config;
            var ct = _cts.Token;
            _ = Task.Run(() => RunAsync(config, ct), ct);
        }

        /// <summary>Connects, subscribes and stays connected; reconnects with growing delays (5 s … 2 min).</summary>
        private async Task RunAsync(HomeAssistantConfig config, CancellationToken ct)
        {
            var token = _context.Unprotect(config.Token);
            if (token is null)
            {
                SetStatus(L.T("Der Token lässt sich nicht entschlüsseln (anderer PC oder Benutzer) – bitte neu eintragen.",
                    "The token cannot be decrypted (different PC or user) – please enter it again."));
                return;
            }
            var delay = TimeSpan.FromSeconds(5);
            while (!ct.IsCancellationRequested)
            {
                try
                {
                    SetStatus(L.T("Verbinde …", "Connecting …"));
                    await using var client = await HomeAssistantClient.ConnectAsync(config.Url, token, ct);
                    var areas = config.GroupByArea ? await LoadAreasAsync(client, ct) : HaAreas.Empty;
                    _context.Dispatcher.Invoke(() => { _client = client; _areas = areas; });
                    await client.SubscribeEntitiesAsync(config.Entities, ev => _context.Dispatcher.BeginInvoke(() => OnEvent(ev, ct)), ct);
                    SetStatus("");
                    delay = TimeSpan.FromSeconds(5);

                    await client.Closed.WaitAsync(ct);
                    SetStatus(L.T("Verbindung verloren – verbinde neu …", "Connection lost – reconnecting …"));
                }
                catch (OperationCanceledException) when (ct.IsCancellationRequested)
                {
                    return;
                }
                catch (HomeAssistantException ex) when (ex.AuthenticationFailed)
                {
                    SetStatus(ex.Message);
                    _context.Log($"{config.Url}: {ex.Message}");
                    return; // retrying won't help until the token is changed
                }
                catch (Exception ex) when (ex is HomeAssistantException or System.Net.WebSockets.WebSocketException or UriFormatException or TimeoutException or OperationCanceledException or IOException)
                {
                    var reason = ex is OperationCanceledException ? L.T("Zeitüberschreitung", "timeout") : (ex.InnerException ?? ex).Message;
                    SetStatus(L.T($"Nicht erreichbar: {reason}", $"Not reachable: {reason}"));
                    _context.Log($"{config.Url}: {reason}");
                }
                finally
                {
                    _ = _context.Dispatcher.BeginInvoke(() => _client = null);
                }
                try { await Task.Delay(delay, ct); } catch (OperationCanceledException) { return; }
                delay = TimeSpan.FromSeconds(Math.Min(120, delay.TotalSeconds * 2));
            }
        }

        /// <summary>Area names for grouping. Optional: without them the rows simply aren't grouped.</summary>
        private static async Task<HaAreas> LoadAreasAsync(HomeAssistantClient client, CancellationToken ct)
        {
            try
            {
                return HomeAssistant.ParseAreas(
                    await client.RequestAsync("config/area_registry/list", ct: ct),
                    await client.RequestAsync("config/device_registry/list", ct: ct),
                    await client.RequestAsync("config/entity_registry/list", ct: ct));
            }
            catch (HomeAssistantException) { return HaAreas.Empty; }
        }

        private void OnEvent(JsonObject ev, CancellationToken ct)
        {
            if (ct.IsCancellationRequested) return; // event of a connection that was replaced meanwhile
            var touched = new List<string>();
            foreach (var key in new[] { "a", "c" })
                if (ev[key] is JsonObject o) touched.AddRange(o.Select(p => p.Key));
            HomeAssistant.ApplyEntityEvent(_states, ev);
            foreach (var id in touched) _pending.Remove(id);
            _loaded = true;
            QueueRender();
        }

        private void SetStatus(string text) => _context.Dispatcher.BeginInvoke(() =>
        {
            _status.Text = text;
            _status.Visibility = text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        });

        // --- actions --------------------------------------------------------------------------------------

        private async void Operate(HaEntity entity, JsonObject? data = null, string? service = null)
        {
            if (_client is not { } client || HomeAssistant.ServiceFor(entity) is not { } call) return;
            _pending[entity.EntityId] = DateTime.UtcNow;
            _pendingTimeout.Stop();
            _pendingTimeout.Start();
            Render();
            try
            {
                await client.CallServiceAsync(call.Domain, service ?? call.Service, entity.EntityId, data);
                if (HomeAssistant.ControlFor(entity) == HaControl.Press) { _pending.Remove(entity.EntityId); Render(); } // no state change follows
            }
            catch (HomeAssistantException ex)
            {
                _pending.Remove(entity.EntityId);
                SetStatus($"{entity.Name}: {ex.Message}");
                Render();
            }
        }

        // --- view -----------------------------------------------------------------------------------------

        private void QueueRender()
        {
            if (_renderQueued) return;
            _renderQueued = true;
            _context.Dispatcher.BeginInvoke(() => { _renderQueued = false; Render(); }); // coalesces bursts of updates
        }

        private void Render()
        {
            _list.Children.Clear();
            foreach (var (area, ids) in HomeAssistant.Arrange(_config.Entities, _areas, _config.GroupByArea))
            {
                if (area is not null)
                    _list.Children.Add(new TextBlock
                    {
                        Text = area,
                        FontWeight = FontWeights.SemiBold,
                        Opacity = 0.85,
                        Margin = new Thickness(0, _list.Children.Count == 0 ? 2 : 10, 0, 2),
                    });
                foreach (var id in ids) _list.Children.Add(Row(id));
            }
        }

        private FrameworkElement Row(string id)
        {
            var theme = _context.Theme;
            if (!_states.TryGetValue(id, out var e))
                return RowLayout(id, _loaded ? L.T("nicht gefunden", "not found") : "…", null, theme.Muted, 0.6);

            var control = HomeAssistant.ControlFor(e);
            var pending = _pending.ContainsKey(id);
            FrameworkElement? widget = control switch
            {
                HaControl.Toggle when !e.IsUnavailable => Switch(HomeAssistant.IsOn(e), theme),
                HaControl.Press when !e.IsUnavailable => PressButton(e, theme),
                _ => null,
            };
            // Toggles show their state as the switch; only a level (brightness, cover position) is added as text.
            var state = control == HaControl.Toggle && !e.IsUnavailable ? Level(e) : HomeAssistant.FormatState(e);

            var row = RowLayout(e.Name, state, widget, control == HaControl.None ? theme.Foreground : theme.Muted, e.IsUnavailable || pending ? 0.5 : 1);
            row.ToolTip = id;
            if (widget is null) return row;

            row.Cursor = Cursors.Hand;
            var hover = Tint(theme.Foreground, 0x22);
            row.Background = Brushes.Transparent; // hit-testable across the whole row
            row.MouseEnter += (_, _) => row.Background = hover;
            row.MouseLeave += (_, _) => row.Background = Brushes.Transparent;
            row.MouseLeftButtonUp += (_, args) => { Operate(e); args.Handled = true; };
            if (HomeAssistant.SupportsBrightness(e))
            {
                // Only over the switch, so the wheel still scrolls a long list everywhere else.
                widget.ToolTip = L.T("Klick: an/aus · Mausrad: Helligkeit", "Click: on/off · Mouse wheel: brightness");
                widget.MouseWheel += (_, args) =>
                {
                    if (CtrlDown) return; // Ctrl+wheel stays icon size
                    Operate(e, new JsonObject { ["brightness_step_pct"] = args.Delta > 0 ? 10 : -10 }, "turn_on");
                    args.Handled = true;
                };
            }
            return row;
        }

        // Paddocks never take keyboard focus, so WPF's Keyboard.Modifiers isn't updated for them.
        [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int vk);
        private static bool CtrlDown => (GetAsyncKeyState(0x11) & 0x8000) != 0;

        private static string Level(HaEntity e) =>
            !HomeAssistant.IsOn(e) ? ""
            : e.Domain == "light" && HomeAssistant.BrightnessPercent(e) is { } brightness ? $"{brightness} %"
            : e.Domain == "cover" && e.Attributes["current_position"] is JsonValue v && v.TryGetValue<double>(out var position) ? $"{position:0} %"
            : "";

        private static Grid RowLayout(string name, string state, FrameworkElement? control, Brush stateBrush, double opacity)
        {
            // No margin between rows (no dead gaps when clicking): the height comes from MinHeight. The row reaches
            // 6 px beyond the list on both sides so the hover highlight has some air around the text.
            const double Inset = 6;
            var grid = new Grid { Opacity = opacity, MinHeight = 30, Margin = new Thickness(-Inset, 0, -Inset, 0) };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var label = new TextBlock { Text = name, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(Inset, 0, 0, 0) };
            var value = new TextBlock { Text = state, Foreground = stateBrush, Margin = new Thickness(8, 0, control is null ? Inset : 0, 0), VerticalAlignment = VerticalAlignment.Center };
            if (control is null) value.FontWeight = FontWeights.SemiBold;
            Grid.SetColumn(value, 1);
            grid.Children.Add(label);
            grid.Children.Add(value);
            if (control is not null)
            {
                control.Margin = new Thickness(8, 0, Inset, 0);
                Grid.SetColumn(control, 2);
                grid.Children.Add(control);
            }
            return grid;
        }

        /// <summary>The colour of <paramref name="brush"/> with another alpha (hover tint from the text colour).</summary>
        private static Brush Tint(Brush brush, byte alpha)
        {
            if (brush is not SolidColorBrush solid) return Brushes.Transparent;
            var tint = new SolidColorBrush(Color.FromArgb(alpha, solid.Color.R, solid.Color.G, solid.Color.B));
            tint.Freeze();
            return tint;
        }

        private static FrameworkElement Switch(bool on, IWidgetTheme theme) => new Border
        {
            Width = 34,
            Height = 18,
            CornerRadius = new CornerRadius(9),
            Background = on ? theme.Accent : Brushes.Transparent,
            BorderBrush = on ? theme.Accent : theme.Muted,
            BorderThickness = new Thickness(1.5),
            VerticalAlignment = VerticalAlignment.Center,
            Child = new Ellipse
            {
                Width = 10,
                Height = 10,
                Margin = new Thickness(3, 0, 3, 0),
                Fill = on ? Brushes.White : theme.Muted,
                HorizontalAlignment = on ? HorizontalAlignment.Right : HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Center,
            },
        };

        private static FrameworkElement PressButton(HaEntity e, IWidgetTheme theme) => new Border
        {
            CornerRadius = new CornerRadius(4),
            BorderBrush = theme.Accent,
            BorderThickness = new Thickness(1),
            Padding = new Thickness(8, 1, 8, 2),
            VerticalAlignment = VerticalAlignment.Center,
            Child = new TextBlock
            {
                Text = e.Domain switch { "scene" => L.T("Aktivieren", "Activate"), "script" => L.T("Starten", "Run"), _ => L.T("Drücken", "Press") },
                FontSize = 11,
                Foreground = theme.Accent,
            },
        };
    }
}
