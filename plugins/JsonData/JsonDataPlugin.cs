using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using Paddock.Plugins;

namespace Paddock.Widgets;

/// <summary>Values from any JSON API (Proxmox, Uptime Kuma, Glances, …), picked in a dialog – no code needed.</summary>
public sealed class JsonDataPlugin : IWidgetPlugin
{
    public string Id => "json";
    public string DisplayName => L.T("JSON-Daten", "JSON data");
    public string Description => L.T("Werte aus einer beliebigen JSON-Schnittstelle (Proxmox, Uptime Kuma, Glances, …) – ohne Code.",
        "Values from any JSON API (Proxmox, Uptime Kuma, Glances, …) – without code.");
    public IReadOnlyList<string> SecretSettings => ["secret"];
    public bool HasSettingsDialog => true;

    public JsonObject CreateDefaultSettings() => WidgetSettings.Write(new DataWidgetConfig());

    public IWidget Create(IWidgetContext context) => new Widget(context);

    public JsonObject? EditSettings(JsonObject current, Window? owner)
    {
        var dialog = new JsonDataSettingsWindow(current) { Owner = owner };
        return dialog.ShowDialog() == true ? dialog.Result : null;
    }

    private sealed class Widget : IWidget, IWidgetValues
    {
        private const int HistoryLength = 60;
        private readonly IWidgetContext _context;
        private readonly DispatcherTimer _poll = new();
        private readonly StackPanel _rows = new() { Margin = new Thickness(12, 4, 12, 2) };
        private readonly TextBlock _status = new() { FontSize = 10, Margin = new Thickness(12, 2, 12, 8), TextWrapping = TextWrapping.Wrap };
        private readonly Dictionary<int, List<double>> _history = [];
        private DataWidgetConfig _config;
        private JsonDataSource? _source;
        private CancellationTokenSource _cts = new();
        private JsonNode? _data;
        private DateTime? _updated;
        private string? _error;
        private bool _paused, _busy;

        public Widget(IWidgetContext context)
        {
            _context = context;
            _config = WidgetSettings.Read<DataWidgetConfig>(context.Settings);
            _status.Foreground = context.Theme.Muted;
            var root = new DockPanel();
            DockPanel.SetDock(_status, Dock.Bottom);
            root.Children.Add(_status);
            root.Children.Add(new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = _rows });
            View = root;
            _poll.Tick += async (_, _) => await RefreshAsync();
            Restart();
        }

        public FrameworkElement View { get; }

        public IReadOnlyList<WidgetValue> Values => _config.Items.Select(item =>
        {
            var row = _data is null ? new StatusRow(item.Label, "–", StatusLevel.None) : DataWidget.Evaluate(_data, item);
            return new WidgetValue(item.Path, item.Label, _error is null ? row.Value : "–", (WidgetLevel)row.Level);
        }).ToList();

        public void ApplySettings(JsonObject settings)
        {
            _config = WidgetSettings.Read<DataWidgetConfig>(settings);
            _data = null;
            _updated = null;
            _history.Clear(); // items may have been reordered or replaced
            Restart();
        }

        public void SetPaused(bool paused)
        {
            if (_paused == paused) return;
            _paused = paused;
            Restart();
        }

        public void Dispose()
        {
            _poll.Stop();
            _cts.Cancel();
            _source?.Dispose();
        }

        private void Restart()
        {
            _poll.Stop();
            _cts.Cancel();
            _cts = new CancellationTokenSource();
            _source?.Dispose();
            _source = new JsonDataSource(_config);
            _error = null;
            Render();
            if (_paused) return;
            if (string.IsNullOrWhiteSpace(_config.Url) || _config.Items.Count == 0) return;
            _poll.Interval = TimeSpan.FromSeconds(Math.Max(10, _config.IntervalSeconds));
            _poll.Start();
            _ = RefreshAsync();
        }

        private async Task RefreshAsync()
        {
            if (_busy || _source is not { } source) return;
            _busy = true;
            var ct = _cts.Token;
            var config = _config;
            try
            {
                var secret = config.Secret.Length > 0 ? _context.Unprotect(config.Secret) : null;
                if (config.Secret.Length > 0 && secret is null)
                    throw new DataSourceException(L.T("Das Geheimnis lässt sich nicht entschlüsseln (anderer PC oder Benutzer) – bitte neu eintragen.",
                        "The secret cannot be decrypted (different PC or user) – please enter it again."));
                var data = await Task.Run(() => source.FetchAsync(secret, ct), ct);
                if (ct.IsCancellationRequested) return;
                if (source.NewPin is { } pin) PinCertificate(config, pin);
                _data = data;
                _updated = DateTime.Now;
                _error = null;
                Record();
            }
            catch (DataSourceException ex)
            {
                if (ct.IsCancellationRequested) return;
                if (ex.Message != _error) _context.Log(ex.Message); // log changes only, not every poll
                _error = ex.Message;
            }
            catch (OperationCanceledException) { return; }
            finally { _busy = false; }
            Render();
        }

        private void PinCertificate(DataWidgetConfig config, string fingerprint)
        {
            if (!ReferenceEquals(config, _config)) return; // settings were edited meanwhile
            config.CertFingerprint = fingerprint;
            var settings = (JsonObject)_context.Settings.DeepClone();
            settings["certFingerprint"] = fingerprint;
            _context.SaveSettings(settings);
            _context.Log(L.T($"Zertifikat gemerkt ({fingerprint[..16]}…)", $"Certificate remembered ({fingerprint[..16]}…)"));
        }

        private void Record()
        {
            for (var i = 0; i < _config.Items.Count; i++)
            {
                if (!_config.Items[i].Sparkline || DataWidget.Evaluate(_data, _config.Items[i]).Number is not { } value) continue;
                if (!_history.TryGetValue(i, out var list)) _history[i] = list = [];
                list.Add(value);
                if (list.Count > HistoryLength) list.RemoveAt(0);
            }
        }

        // --- view -----------------------------------------------------------------------------------------

        private void Render()
        {
            _rows.Children.Clear();
            if (string.IsNullOrWhiteSpace(_config.Url) || _config.Items.Count == 0)
            {
                _status.Text = L.T("Rechtsklick auf den Titel → Widget bearbeiten: Adresse eintragen, abrufen und Werte auswählen.",
                    "Right-click the title → Edit widget: enter an address, fetch it and choose values.");
                return;
            }
            var rows = _config.Items.Select(item => _data is null ? new StatusRow(item.Label, "–", StatusLevel.None) : DataWidget.Evaluate(_data, item)).ToList();
            var withDots = rows.Any(r => r.Level != StatusLevel.None);
            for (var i = 0; i < rows.Count; i++)
            {
                _rows.Children.Add(Row(rows[i], withDots));
                if (_config.Items[i].Sparkline) _rows.Children.Add(Sparkline(_history.GetValueOrDefault(i), rows[i].Level));
            }
            _status.Text = _paused ? L.T("Pausiert", "Paused") : _error ?? (_updated is { } t ? L.T($"Stand {t:HH:mm:ss}", $"As of {t:HH:mm:ss}") : L.T("Lade …", "Loading …"));
            _status.Foreground = _error is null ? _context.Theme.Muted : _context.Theme.Warning;
        }

        private Brush LevelBrush(StatusLevel level) => level switch
        {
            StatusLevel.Ok => _context.Theme.Ok,
            StatusLevel.Warning => _context.Theme.Warning,
            StatusLevel.Critical => _context.Theme.Critical,
            _ => _context.Theme.Foreground,
        };

        private FrameworkElement Row(StatusRow row, bool withDot)
        {
            var grid = new Grid { Margin = new Thickness(0, 3, 0, 3), ToolTip = row.Detail };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = withDot ? new GridLength(16) : new GridLength(0) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            if (withDot && row.Level != StatusLevel.None)
                grid.Children.Add(new Ellipse { Width = 8, Height = 8, Fill = LevelBrush(row.Level), VerticalAlignment = VerticalAlignment.Center });
            var label = new TextBlock { Text = row.Label, Foreground = _context.Theme.Foreground, Opacity = 0.85, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
            var value = new TextBlock
            {
                Text = row.Value,
                FontWeight = FontWeights.SemiBold,
                Foreground = row.Level is StatusLevel.Warning or StatusLevel.Critical ? LevelBrush(row.Level) : _context.Theme.Foreground,
                Margin = new Thickness(10, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center,
            };
            Grid.SetColumn(label, 1);
            Grid.SetColumn(value, 2);
            grid.Children.Add(label);
            grid.Children.Add(value);
            return grid;
        }

        private FrameworkElement Sparkline(List<double>? values, StatusLevel level)
        {
            var canvas = new Canvas { Height = 18, Margin = new Thickness(0, 0, 0, 4), ClipToBounds = true };
            if (values is not { Count: >= 2 }) return canvas;
            var line = new Polyline { Stroke = level == StatusLevel.None ? _context.Theme.Accent : LevelBrush(level), StrokeThickness = 1.3, Opacity = 0.9 };
            canvas.Children.Add(line);
            canvas.SizeChanged += (_, _) =>
            {
                double min = values.Min(), max = values.Max(), w = canvas.ActualWidth, h = canvas.ActualHeight;
                var range = max - min < 1e-9 ? 1 : max - min;
                var step = w / (HistoryLength - 1);
                // Newest value at the right edge; the line grows leftwards while the history fills.
                line.Points = new PointCollection(values.Select((v, i) =>
                    new Point(w - (values.Count - 1 - i) * step, h - 1 - (v - min) / range * (h - 2))));
            };
            return canvas;
        }
    }
}
