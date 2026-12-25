using System.Globalization;
using System.Net.Http;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Threading;
using Paddock.Plugins;

namespace Paddock.Widgets;

/// <summary>Upcoming appointments from ICS feeds (Outlook, Google, Nextcloud, …) with a join button for online meetings.</summary>
public sealed class CalendarPlugin : IWidgetPlugin
{
    public string Id => "calendar";
    public string DisplayName => L.T("Kalender", "Calendar");
    public string Description => L.T("Nächste Termine aus ICS-Kalendern (Outlook, Google, Nextcloud) mit „Beitreten“ für Online-Meetings.",
        "Upcoming events from ICS calendars (Outlook, Google, Nextcloud) with a “Join” button for online meetings.");

    // Published/private ICS links are capabilities: whoever has the link can read the whole calendar.
    public IReadOnlyList<string> SecretSettings => ["feeds"];

    public string SettingsHelp =>
        L.T(
            "feeds: ICS-Adressen oder Dateipfade. Outlook: Einstellungen → Kalender → Freigegebene Kalender → Kalender veröffentlichen → ICS-Link. " +
            "Google: Kalendereinstellungen → „Privatadresse im iCal-Format“. webcal:// wird automatisch zu https://.\n" +
            "days: wie viele Tage im Voraus, max: höchstens so viele Termine, intervalMinutes: wie oft neu geladen wird.",
            "feeds: ICS addresses or file paths. Outlook: Settings → Calendar → Shared calendars → Publish a calendar → ICS link. " +
            "Google: calendar settings → “Secret address in iCal format”. webcal:// is changed to https:// automatically.\n" +
            "days: how many days ahead, max: at most this many events, intervalMinutes: how often to reload.");

    public JsonObject CreateDefaultSettings() => WidgetSettings.Write(new CalendarConfig());

    public IWidget Create(IWidgetContext context) => new Widget(context);

    private sealed class Widget : IWidget
    {
        private readonly IWidgetContext _context;
        private readonly StackPanel _list = new() { Margin = new Thickness(10, 4, 10, 8) };
        private readonly DispatcherTimer _reload = new(), _tick = new() { Interval = TimeSpan.FromMinutes(1) };
        private CalendarConfig _config;
        private List<CalendarEvent> _events = [];
        private List<string> _errors = [];
        private bool _paused, _loading;
        private int _quickRetries;
        private const int MaxQuickRetries = 3;
        private TimeSpan ReloadInterval => TimeSpan.FromMinutes(Math.Max(5, _config.IntervalMinutes));

        public Widget(IWidgetContext context)
        {
            _context = context;
            _config = WidgetSettings.Read<CalendarConfig>(context.Settings);
            View = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = _list };
            _reload.Tick += async (_, _) => await LoadAsync();
            _tick.Tick += (_, _) => Render(); // "now" highlight and past events move on even without reloading
            Restart();
        }

        public FrameworkElement View { get; }

        public void ApplySettings(JsonObject settings)
        {
            _config = WidgetSettings.Read<CalendarConfig>(settings);
            Restart();
        }

        public void SetPaused(bool paused)
        {
            if (_paused == paused) return;
            _paused = paused;
            Restart();
        }

        private void Restart()
        {
            _reload.Stop();
            _tick.Stop();
            if (_paused) return;
            _quickRetries = 0;
            _reload.Interval = ReloadInterval;
            _reload.Start();
            _tick.Start();
            _ = LoadAsync();
        }

        private async Task LoadAsync()
        {
            if (_loading) return;
            _loading = true;
            var config = _config;
            var from = DateTimeOffset.Now.Date;
            var to = from.AddDays(Math.Clamp(config.Days, 1, 31));
            var events = new List<CalendarEvent>();
            var errors = new List<string>();
            foreach (var stored in config.Feeds.Where(f => !string.IsNullOrWhiteSpace(f)))
            {
                if (_context.Unprotect(stored) is not { } feed)
                {
                    errors.Add(L.T("Eine Kalender-Adresse lässt sich nicht entschlüsseln (anderer PC oder Benutzer) – bitte neu eintragen.",
                        "A calendar address cannot be decrypted (different PC or user) – please enter it again."));
                    continue;
                }
                try
                {
                    var text = await ReadFeedAsync(feed.Trim());
                    events.AddRange(await Task.Run(() => Ics.Occurrences(text, from, to)));
                }
                catch (Exception ex) when (ex is HttpRequestException or IOException or UnauthorizedAccessException or TaskCanceledException or UriFormatException or FormatException)
                {
                    errors.Add($"{ShortName(feed)}: {(ex.InnerException ?? ex).Message}");
                }
            }
            _events = [.. events.OrderBy(e => e.Start)];
            _errors = errors;
            // Right after logon the network may not be up yet; don't wait a full interval (default: many minutes) then.
            if (errors.Count > 0 && _quickRetries < MaxQuickRetries)
            {
                _quickRetries++;
                _reload.Interval = TimeSpan.FromSeconds(30);
            }
            else _reload.Interval = ReloadInterval;
            if (errors.Count == 0) _quickRetries = 0;
            foreach (var e in errors) _context.Log(e);
            _loading = false;
            Render();
        }

        private async Task<string> ReadFeedAsync(string feed)
        {
            if (feed.StartsWith("webcal://", StringComparison.OrdinalIgnoreCase)) feed = "https://" + feed["webcal://".Length..];
            if (feed.StartsWith("http", StringComparison.OrdinalIgnoreCase)) return await _context.Http.GetStringAsync(feed);
            return await File.ReadAllTextAsync(_context.ExpandPath(feed));
        }

        private static string ShortName(string feed) =>
            Uri.TryCreate(feed, UriKind.Absolute, out var u) && u.Scheme.StartsWith("http") ? u.Host : Path.GetFileName(feed);

        private void Render()
        {
            _list.Children.Clear();
            var now = DateTimeOffset.Now;
            if (_config.Feeds.Count == 0)
            {
                _list.Children.Add(Muted(L.T("Noch kein Kalender eingetragen – Rechtsklick auf den Titel → Widget bearbeiten.",
                    "No calendar entered yet – right-click the title → Edit widget.")));
                return;
            }
            var upcoming = _events.Where(e => e.End > now || (e.AllDay && e.Start.Date == now.Date)).Take(Math.Max(1, _config.Max)).ToList();
            if (upcoming.Count == 0 && _errors.Count == 0) _list.Children.Add(Muted(_loading ? L.T("Lade …", "Loading …") : L.T("Keine Termine in den nächsten Tagen.", "No events in the next few days.")));

            DateTime? day = null;
            foreach (var e in upcoming)
            {
                var d = e.Start.LocalDateTime.Date < now.Date ? now.Date : e.Start.LocalDateTime.Date;
                if (day != d)
                {
                    day = d;
                    _list.Children.Add(new TextBlock { Text = DayLabel(d, now.Date), FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, _list.Children.Count == 0 ? 2 : 10, 0, 3), Opacity = 0.85 });
                }
                _list.Children.Add(Row(e, now));
            }
            foreach (var err in _errors) _list.Children.Add(new TextBlock { Text = err, Foreground = _context.Theme.Warning, TextWrapping = TextWrapping.Wrap, FontSize = 11, Margin = new Thickness(0, 6, 0, 0) });
        }

        private FrameworkElement Row(CalendarEvent e, DateTimeOffset now)
        {
            var running = !e.AllDay && e.Start <= now && e.End > now;
            var time = e.AllDay ? L.T("ganztägig", "all day") : $"{e.Start.LocalDateTime:HH:mm}–{e.End.LocalDateTime:HH:mm}";
            var grid = new Grid { Margin = new Thickness(0, 2, 0, 2) };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(4) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var bar = new Border { Background = running ? _context.Theme.Accent : _context.Theme.Muted, CornerRadius = new CornerRadius(2), Opacity = running ? 1 : 0.5 };
            var text = new TextBlock { Margin = new Thickness(8, 0, 6, 0), TextWrapping = TextWrapping.Wrap };
            text.Inlines.Add(new Run(time + "  ") { FontSize = 11, Foreground = running ? _context.Theme.Accent : _context.Theme.Muted });
            text.Inlines.Add(new Run(e.Title) { FontWeight = running ? FontWeights.SemiBold : FontWeights.Normal });
            if (!string.IsNullOrWhiteSpace(e.Location) && e.Location != e.JoinUrl)
                text.Inlines.Add(new Run("\n" + e.Location) { FontSize = 11, Foreground = _context.Theme.Muted });
            Grid.SetColumn(text, 1);
            grid.Children.Add(bar);
            grid.Children.Add(text);

            if (e.JoinUrl is { } url)
            {
                var join = new Button { Content = L.T("Beitreten", "Join"), Padding = new Thickness(8, 1, 8, 2), VerticalAlignment = VerticalAlignment.Center, ToolTip = url, Cursor = System.Windows.Input.Cursors.Hand };
                join.Click += (_, _) => _context.Open(url);
                Grid.SetColumn(join, 2);
                grid.Children.Add(join);
            }
            return grid;
        }

        private static string DayLabel(DateTime day, DateTime today) =>
            day == today ? L.T("Heute", "Today") : day == today.AddDays(1) ? L.T("Morgen", "Tomorrow") : day.ToString(L.T("dddd, d. MMMM", "dddd, MMMM d"), L.Names);

        private TextBlock Muted(string text) => new() { Text = text, Foreground = _context.Theme.Muted, TextWrapping = TextWrapping.Wrap };

        public void Dispose()
        {
            _reload.Stop();
            _tick.Stop();
        }
    }
}
