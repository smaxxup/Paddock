using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using Paddock.Plugins;

namespace Paddock.Widgets;

/// <summary>Runs a command of the user periodically and shows what it prints.</summary>
public sealed class ScriptPlugin : IWidgetPlugin
{
    public string Id => "script";
    public string DisplayName => L.T("Skript", "Script");
    public string Description => L.T("Ausgabe eines eigenen Skripts oder Programms (PowerShell, Python, …).",
        "Output of your own script or program (PowerShell, Python, …).");
    public bool HasSettingsDialog => true;

    public JsonObject CreateDefaultSettings() => WidgetSettings.Write(new ScriptWidgetConfig());

    public IWidget Create(IWidgetContext context) => new Widget(context);

    public JsonObject? EditSettings(JsonObject current, Window? owner)
    {
        var dialog = new ScriptSettingsWindow(current) { Owner = owner };
        return dialog.ShowDialog() == true ? dialog.Result : null;
    }

    private sealed class Widget : IWidget, IWidgetValues
    {
        private readonly IWidgetContext _context;
        private readonly DispatcherTimer _timer = new();
        private readonly StackPanel _rows = new() { Margin = new Thickness(12, 4, 12, 2) };
        private readonly TextBlock _status = new() { FontSize = 10, Margin = new Thickness(12, 2, 12, 8), TextWrapping = TextWrapping.Wrap, Background = Brushes.Transparent };
        private ScriptWidgetConfig _config;
        private CancellationTokenSource _cts = new();
        private IReadOnlyList<ScriptRow> _items = [];
        private string? _text, _error;
        private DateTime? _updated;
        private bool _paused, _busy;

        public Widget(IWidgetContext context)
        {
            _context = context;
            _config = WidgetSettings.Read<ScriptWidgetConfig>(context.Settings);
            _status.MouseLeftButtonUp += async (_, _) => await RunAsync();
            var root = new DockPanel();
            DockPanel.SetDock(_status, Dock.Bottom);
            root.Children.Add(_status);
            root.Children.Add(new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = _rows });
            View = root;
            _timer.Tick += async (_, _) => await RunAsync();
            Restart();
        }

        public FrameworkElement View { get; }

        /// <summary>Values of a failed run would look current on a Stream Deck key.</summary>
        public IReadOnlyList<WidgetValue> Values => ScriptOutput.Values(_items, _text)
            .Select(v => _error is null ? v : v with { Text = "–", Level = WidgetLevel.None, Progress = null }).ToList();

        private bool IsConfigured => !string.IsNullOrWhiteSpace(_config.Command);

        public void ApplySettings(JsonObject settings)
        {
            _config = WidgetSettings.Read<ScriptWidgetConfig>(settings);
            (_items, _text, _updated) = ([], null, null);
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
            _timer.Stop();
            _cts.Cancel();
        }

        private void Restart()
        {
            _timer.Stop();
            _cts.Cancel(); // ends a running script
            _cts = new CancellationTokenSource();
            _busy = false;
            _error = null;
            Render();
            if (_paused || !IsConfigured) return;
            _timer.Interval = TimeSpan.FromSeconds(Math.Clamp(_config.IntervalSeconds, 5, 86400));
            _timer.Start();
            _ = RunAsync();
        }

        private async Task RunAsync()
        {
            if (_busy || _paused || !IsConfigured) return; // a slow script never runs twice at the same time
            _busy = true;
            var ct = _cts.Token;
            var config = _config;
            var command = _context.ExpandPath(config.Command.Trim());
            var arguments = Environment.ExpandEnvironmentVariables(config.Arguments);
            var timeout = TimeSpan.FromSeconds(Math.Clamp(config.TimeoutSeconds, 1, 600));
            string? error = null;
            try
            {
                var result = await Task.Run(() => ScriptRunner.RunAsync(command, arguments, timeout, ct), ct);
                if (ct.IsCancellationRequested) return;
                if (result.ExitCode != 0)
                {
                    var reason = result.Errors.Split('\n').Select(l => l.Trim()).FirstOrDefault(l => l.Length > 0);
                    error = L.T($"Fehlercode {result.ExitCode}", $"Exit code {result.ExitCode}") + (reason is null ? "" : $": {reason}");
                }
                // A failed run that printed nothing keeps the last values on screen, next to the error.
                if (result.ExitCode == 0 || result.Output.Trim().Length > 0)
                {
                    (_items, _text) = ScriptOutput.Parse(result.Output);
                    _updated = DateTime.Now;
                }
            }
            catch (OperationCanceledException) { return; } // Restart or Dispose; a new run may already be on its way
            catch (ScriptException ex) { error = ex.Message; }
            finally { if (!ct.IsCancellationRequested) _busy = false; }
            if (ct.IsCancellationRequested) return;
            if (error is not null && error != _error) _context.Log(error); // changes only, not every run
            _error = error;
            Render();
        }

        // --- view -----------------------------------------------------------------------------------------

        private void Render()
        {
            _rows.Children.Clear();
            _status.Foreground = _error is null ? _context.Theme.Muted : _context.Theme.Warning;
            _status.Cursor = IsConfigured ? Cursors.Hand : null;
            _status.ToolTip = IsConfigured ? L.T("Klick: jetzt ausführen", "Click: run now") : null;
            if (!IsConfigured)
            {
                _status.Text = L.T("Rechtsklick auf den Titel → Widget bearbeiten: Skript auswählen.",
                    "Right-click the title → Edit widget: choose a script.");
                return;
            }
            var withDots = _items.Any(r => r.Level != WidgetLevel.None);
            foreach (var row in _items) _rows.Children.Add(Row(row, withDots));
            if (_text is not null)
                _rows.Children.Add(new TextBlock { Text = _text, Foreground = _context.Theme.Foreground, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 3, 0, 3) });
            _status.Text = _paused ? L.T("Pausiert", "Paused") : _error ?? (_updated is { } t ? L.T($"Stand {t:HH:mm:ss}", $"As of {t:HH:mm:ss}") : L.T("Läuft …", "Running …"));
        }

        private Brush LevelBrush(WidgetLevel level) => level switch
        {
            WidgetLevel.Ok => _context.Theme.Ok,
            WidgetLevel.Warning => _context.Theme.Warning,
            WidgetLevel.Critical => _context.Theme.Critical,
            _ => _context.Theme.Foreground,
        };

        private FrameworkElement Row(ScriptRow row, bool withDot)
        {
            var grid = new Grid { Margin = new Thickness(0, 3, 0, 3), ToolTip = row.Detail, Background = Brushes.Transparent };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(withDot ? 16 : 0) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            if (row.Level != WidgetLevel.None)
                grid.Children.Add(new Ellipse { Width = 8, Height = 8, Fill = LevelBrush(row.Level), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center });
            var label = new TextBlock { Text = row.Label, Foreground = _context.Theme.Foreground, Opacity = 0.85, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
            var value = new TextBlock
            {
                Text = row.Value,
                FontWeight = FontWeights.SemiBold,
                Foreground = row.Level is WidgetLevel.Warning or WidgetLevel.Critical ? LevelBrush(row.Level) : _context.Theme.Foreground,
                Margin = new Thickness(10, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center,
            };
            Grid.SetColumn(label, 1);
            Grid.SetColumn(value, 2);
            grid.Children.Add(label);
            grid.Children.Add(value);
            if (row.Progress is { } progress)
            {
                var bar = LevelBar.Create(progress, row.Level == WidgetLevel.None ? _context.Theme.Accent : LevelBrush(row.Level), _context.Theme.Muted);
                Grid.SetRow(bar, 1);
                Grid.SetColumn(bar, 1);
                Grid.SetColumnSpan(bar, 2);
                grid.Children.Add(bar);
            }
            return grid;
        }
    }
}
