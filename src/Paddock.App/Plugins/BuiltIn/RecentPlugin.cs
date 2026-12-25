using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Paddock.Core.Config;
using Paddock.Plugins;

namespace Paddock.App.Plugins.BuiltIn;

public sealed class RecentConfig
{
    public int Max { get; set; } = 20;
    /// <summary>Comma separated, e.g. ".docx,.xlsx,.pdf"; empty = everything (including folders).</summary>
    public string Extensions { get; set; } = ".docx,.xlsx,.pptx,.pdf";
}

/// <summary>Recently used files from Windows' own list (%APPDATA%\Microsoft\Windows\Recent).</summary>
internal sealed partial class RecentPlugin : IWidgetPlugin
{
    public string Id => "recent";
    public string DisplayName => L.T("Zuletzt verwendet", "Recently used");
    public string Description => L.T("Zuletzt geöffnete Dateien (aus der Windows-Liste „Zuletzt verwendet“), optional nach Dateityp gefiltert.",
        "Recently opened files (from the Windows list “Recent files”), optionally filtered by file type.");
    public string SettingsHelp => L.T("max: Anzahl. extensions: z. B. \".docx,.xlsx,.pptx,.pdf\" – leer = alles inklusive Ordner. Doppelklick öffnet.",
        "max: number of entries. extensions: e.g. \".docx,.xlsx,.pptx,.pdf\" – empty = everything including folders. Double-click to open.");

    public JsonObject CreateDefaultSettings() => ConfigStore.ToSettings(new RecentConfig());

    public IWidget Create(IWidgetContext context) => new Widget(context);

    private sealed partial class Widget : IWidget
    {
        private static readonly string RecentFolder = Environment.GetFolderPath(Environment.SpecialFolder.Recent);
        private readonly IWidgetContext _context;
        private readonly StackPanel _list = new() { Margin = new Thickness(6, 4, 6, 8) };
        private readonly DispatcherTimer _debounce = new() { Interval = TimeSpan.FromSeconds(1) };
        private readonly FileSystemWatcher? _watcher;
        private RecentConfig _config;
        private bool _paused;

        public Widget(IWidgetContext context)
        {
            _context = context;
            _config = ConfigStore.FromSettings<RecentConfig>(context.Settings);
            View = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = _list };
            _debounce.Tick += (_, _) => { _debounce.Stop(); Render(); };
            if (Directory.Exists(RecentFolder))
            {
                _watcher = new FileSystemWatcher(RecentFolder, "*.lnk") { NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite };
                FileSystemEventHandler changed = (_, _) => _context.Dispatcher.BeginInvoke(() => { if (!_paused) { _debounce.Stop(); _debounce.Start(); } });
                _watcher.Created += changed;
                _watcher.Changed += changed;
                _watcher.Deleted += changed;
                _watcher.EnableRaisingEvents = true;
            }
            Render();
        }

        public FrameworkElement View { get; }

        public void ApplySettings(JsonObject settings)
        {
            _config = ConfigStore.FromSettings<RecentConfig>(settings);
            Render();
        }

        public void SetPaused(bool paused)
        {
            _paused = paused;
            if (!paused) Render();
        }

        private void Render()
        {
            _list.Children.Clear();
            var filter = _config.Extensions.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
                .Select(e => e.StartsWith('.') ? e : "." + e).ToHashSet(StringComparer.OrdinalIgnoreCase);
            IEnumerable<FileInfo> links;
            try { links = new DirectoryInfo(RecentFolder).EnumerateFiles("*.lnk").OrderByDescending(f => f.LastWriteTimeUtc).ToList(); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { links = []; }

            var shown = 0;
            foreach (var link in links)
            {
                // Windows names the shortcuts after the target: "Bericht.docx.lnk".
                var targetName = Path.GetFileNameWithoutExtension(link.Name);
                var ext = Path.GetExtension(targetName);
                // App launches like "ms-gamingoverlay--…" or "ms-photos… (17)" are recorded too; they aren't files.
                if (ProtocolEntry().IsMatch(targetName) || (ext.Length == 0 && targetName.StartsWith("ms-", StringComparison.Ordinal))) continue;
                if (filter.Count > 0 && !filter.Contains(ext)) continue;
                _list.Children.Add(Row(link, targetName));
                if (++shown >= Math.Max(1, _config.Max)) break;
            }
            if (shown == 0) _list.Children.Add(new TextBlock { Text = L.T("Keine passenden Dateien.", "No matching files."), Foreground = _context.Theme.Muted, Margin = new Thickness(4) });
        }

        private FrameworkElement Row(FileInfo link, string name)
        {
            var icon = new Image { Width = 20, Height = 20, Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
            var dpi = VisualTreeHelper.GetDpi(View).DpiScaleX;
            Infrastructure.IconCache.Request(link.FullName, (int)Math.Round(20 * dpi), link.LastWriteTimeUtc, img => icon.Source = img, lowPriority: true);
            var label = new TextBlock { Text = name, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
            var when = new TextBlock { Text = Ago(link.LastWriteTime), Opacity = 0.55, FontSize = 11, Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            var row = new DockPanel { Margin = new Thickness(4, 2, 4, 2), Background = Brushes.Transparent, Cursor = Cursors.Hand, ToolTip = L.T($"{name}\nDoppelklick öffnet", $"{name}\nDouble-click to open") };
            DockPanel.SetDock(icon, Dock.Left);
            DockPanel.SetDock(when, Dock.Right);
            row.Children.Add(icon);
            row.Children.Add(when);
            row.Children.Add(label);
            row.MouseLeftButtonDown += (_, e) =>
            {
                if (e.ClickCount != 2) return;
                _context.Open(link.FullName); // opening the shortcut opens its target
                e.Handled = true;
            };
            return row;
        }

        /// <summary>Windows names shortcuts for protocol activations "scheme--path", e.g. "ms-screenclip---source=HotKey".</summary>
        [System.Text.RegularExpressions.GeneratedRegex(@"^[a-z][a-z0-9.+]*(-[a-z0-9.+]+)*--")]
        private static partial System.Text.RegularExpressions.Regex ProtocolEntry();

        private static string Ago(DateTime time)
        {
            var age = DateTime.Now - time;
            return age.TotalMinutes < 60 ? L.T($"{Math.Max(1, (int)age.TotalMinutes)} Min.", $"{Math.Max(1, (int)age.TotalMinutes)} min")
                : age.TotalHours < 24 ? L.T($"{(int)age.TotalHours} Std.", $"{(int)age.TotalHours} h")
                : age.TotalDays < 7 ? time.ToString("ddd HH:mm", L.Names)
                : time.ToString("d");
        }

        public void Dispose()
        {
            _debounce.Stop();
            _watcher?.Dispose();
        }
    }
}
