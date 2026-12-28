using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using Paddock.Plugins;

namespace Paddock.Widgets;

/// <summary>Shows how busy processor, memory and graphics card of this PC are.</summary>
public sealed class SystemUsagePlugin : IWidgetPlugin
{
    public string Id => "system-usage";
    public string DisplayName => L.T("Systemauslastung", "System usage");
    public string Description => L.T("Wie stark Prozessor, Arbeitsspeicher und Grafikkarte dieses PCs ausgelastet sind.",
        "How busy the processor, memory and graphics card of this PC are.");
    public string SettingsHelp => L.T(
        "showCpu, showRam, showGpu: was angezeigt wird (true oder false). showHistory: Verlaufslinie. intervalSeconds: Sekunden zwischen zwei Messungen. warnAt und critAt: ab wie viel Prozent gelb und rot.",
        "showCpu, showRam, showGpu: what is shown (true or false). showHistory: history line. intervalSeconds: seconds between two readings. warnAt and critAt: percentages for yellow and red.");

    public JsonObject CreateDefaultSettings() => WidgetSettings.Write(new SystemUsageConfig());

    public IWidget Create(IWidgetContext context) => new Widget(context);

    private sealed class Widget : IWidget, IWidgetValues
    {
        private static readonly TimeSpan FirstInterval = TimeSpan.FromMilliseconds(500); // the first load needs two readings

        private readonly IWidgetContext _context;
        private readonly StackPanel _rows = new() { Margin = new Thickness(12, 4, 12, 8) };
        private readonly TextBlock _hint = new() { Margin = new Thickness(12, 6, 12, 8), TextWrapping = TextWrapping.Wrap };
        private readonly Dictionary<string, Row> _byKey = [];
        private SystemUsageConfig _config;
        private IReadOnlyList<UsageMetric> _metrics = [];
        private CancellationTokenSource? _running;
        private string? _logged;

        public Widget(IWidgetContext context)
        {
            _context = context;
            _config = WidgetSettings.Read<SystemUsageConfig>(context.Settings);
            _hint.Foreground = context.Theme.Muted;
            View = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = new StackPanel { Children = { _hint, _rows } } };
            Start();
        }

        public FrameworkElement View { get; }

        public IReadOnlyList<WidgetValue> Values =>
            _metrics.Select(m => new WidgetValue(m.Key, m.Label, m.PercentText, m.Level(_config), m.Percent / 100)).ToList();

        public void ApplySettings(JsonObject settings)
        {
            _config = WidgetSettings.Read<SystemUsageConfig>(settings);
            Stop();
            _metrics = [];
            Start();
        }

        public void SetPaused(bool paused)
        {
            if (paused) Stop();
            else if (_running is null) Start();
        }

        public void Dispose() => Stop();

        private void Start()
        {
            // A new history as well: the line has no gaps for the time nothing was measured.
            _byKey.Clear();
            _rows.Children.Clear();
            var any = _config.ShowCpu || _config.ShowRam || _config.ShowGpu;
            _hint.Visibility = any ? Visibility.Collapsed : Visibility.Visible;
            _hint.Text = L.T("Nichts ausgewählt. Rechtsklick auf den Titel → Widget bearbeiten.", "Nothing selected. Right-click the title → Edit widget.");
            if (!any) return;
            Render(record: false);
            _running = new CancellationTokenSource();
            _ = RunAsync(_config, _running.Token);
        }

        private void Stop()
        {
            _running?.Cancel();
            _running = null;
        }

        private async Task RunAsync(SystemUsageConfig config, CancellationToken ct)
        {
            UsageReader? reader = null;
            try
            {
                reader = await Task.Run(() => new UsageReader(config.ShowCpu, config.ShowRam, config.ShowGpu));
                for (var first = true; ; first = false)
                {
                    var metrics = await Task.Run(reader.Read);
                    if (ct.IsCancellationRequested) return;
                    if (reader.GpuError is { } error) LogOnce(L.T($"Windows liefert keine GPU-Auslastung: {error}", $"Windows provides no GPU usage: {error}"));
                    _metrics = metrics;
                    Render(record: !first);
                    await Task.Delay(first ? FirstInterval : config.Interval, ct);
                }
            }
            catch (OperationCanceledException) { }
            catch (Exception ex) // keep the desktop alive whatever a graphics driver does
            {
                LogOnce(ex.Message);
                if (ct.IsCancellationRequested) return;
                _hint.Text = L.T($"Auslastung nicht lesbar: {ex.Message}", $"Cannot read the usage: {ex.Message}");
                _hint.Visibility = Visibility.Visible;
            }
            finally { reader?.Dispose(); } // here no reading is under way
        }

        private void LogOnce(string message)
        {
            if (message == _logged) return;
            _logged = message;
            _context.Log(message);
        }

        private void Render(bool record)
        {
            if (!_metrics.Select(m => m.Key).SequenceEqual(_byKey.Keys)) // first reading, or a graphics card came or went
            {
                _byKey.Clear();
                _rows.Children.Clear();
                foreach (var m in _metrics)
                {
                    var row = _byKey[m.Key] = new Row(_context.Theme, _config);
                    _rows.Children.Add(row.View);
                }
            }
            foreach (var m in _metrics) _byKey[m.Key].Update(m, record);
        }
    }

    /// <summary>One value with bar and history. Updated in place, so an open tooltip stays open.</summary>
    private sealed class Row
    {
        private const int HistoryLength = 60;
        private const double HistoryHeight = 22;

        private readonly IWidgetTheme _theme;
        private readonly SystemUsageConfig _config;
        private readonly List<double> _history = [];
        private readonly TextBlock _label = new() { Opacity = 0.85 };
        private readonly TextBlock _detail = new() { FontSize = 11, Margin = new Thickness(8, 0, 8, 0), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
        private readonly TextBlock _percent = new() { FontWeight = FontWeights.SemiBold, MinWidth = 38, TextAlignment = TextAlignment.Right };
        private readonly Border _bar = new();
        private readonly Canvas _chart = new() { Height = HistoryHeight, Margin = new Thickness(0, 3, 0, 0), ClipToBounds = true };
        private readonly Polyline _line = new() { StrokeThickness = 1.5, StrokeLineJoin = PenLineJoin.Round };
        private readonly Polygon _area = new() { Opacity = 0.15 };

        public Row(IWidgetTheme theme, SystemUsageConfig config)
        {
            (_theme, _config) = (theme, config);
            _label.Foreground = theme.Foreground;
            _detail.Foreground = theme.Muted;
            DockPanel.SetDock(_label, Dock.Left);
            DockPanel.SetDock(_percent, Dock.Right);
            _chart.Children.Add(_area);
            _chart.Children.Add(_line);
            _chart.SizeChanged += (_, _) => Draw();
            _chart.Visibility = config.ShowHistory ? Visibility.Visible : Visibility.Collapsed;
            View = new StackPanel { Margin = new Thickness(0, 3, 0, 6), Background = Brushes.Transparent, Children = { new DockPanel { Children = { _label, _percent, _detail } }, _bar, _chart } };
        }

        public StackPanel View { get; }

        public void Update(UsageMetric metric, bool record)
        {
            var level = metric.Level(_config);
            var color = level switch { WidgetLevel.Critical => _theme.Critical, WidgetLevel.Warning => _theme.Warning, _ => _theme.Accent };
            _label.Text = metric.Label;
            _detail.Text = metric.Detail;
            _percent.Text = metric.PercentText;
            _percent.Foreground = level is WidgetLevel.Warning or WidgetLevel.Critical ? color : _theme.Foreground;
            _bar.Child = LevelBar.Create((metric.Percent ?? 0) / 100, color, _theme.Muted);
            _line.Stroke = _area.Fill = color;
            if (!Equals(View.ToolTip, metric.Device)) View.ToolTip = metric.Device;
            if (!record || !_config.ShowHistory || metric.Percent is not { } percent) return;
            _history.Add(percent);
            if (_history.Count > HistoryLength) _history.RemoveAt(0);
            Draw();
        }

        private void Draw()
        {
            double width = _chart.ActualWidth, step = width / (HistoryLength - 1);
            if (width <= 0 || _history.Count < 2) return;
            // Always 0 to 100 %, so a quiet PC looks quiet. The newest value is at the right edge.
            var points = _history.Select((v, i) => new Point(width - (_history.Count - 1 - i) * step, HistoryHeight - 1 - v / 100 * (HistoryHeight - 2))).ToList();
            _line.Points = new PointCollection(points);
            _area.Points = new PointCollection([.. points, new Point(width, HistoryHeight), new Point(points[0].X, HistoryHeight)]);
        }
    }
}
