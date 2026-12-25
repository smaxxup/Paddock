using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;
using Paddock.Plugins;

namespace Paddock.Widgets;

/// <summary>Installed games from Steam, Epic and GOG; double-click starts them through their launcher.</summary>
public sealed class GamesPlugin : IWidgetPlugin
{
    public string Id => "games";
    public string DisplayName => L.T("Spiele", "Games");
    public string Description => L.T("Installierte Spiele aus Steam, Epic und GOG – Doppelklick startet.",
        "Installed games from Steam, Epic and GOG – double-click to start.");

    public string SettingsHelp =>
        L.T(
            "sources: welche Bibliotheken (steam, epic, gog). sort: lastPlayed (zuletzt gespielt, nur Steam kennt das) oder name. " +
            "showCovers: Steam-Cover statt Programm-Icon. max: höchstens so viele Spiele (0 = alle).",
            "sources: which libraries (steam, epic, gog). sort: lastPlayed (only known by Steam) or name. " +
            "showCovers: Steam covers instead of program icons. max: at most this many games (0 = all).");

    public JsonObject CreateDefaultSettings() => WidgetSettings.Write(new GamesConfig { Max = 24 });

    public IWidget Create(IWidgetContext context) => new Widget(context);

    private sealed class Widget : IWidget
    {
        private const double TileWidth = 150, CoverHeight = 70;
        private readonly IWidgetContext _context;
        private readonly WrapPanel _tiles = new() { Margin = new Thickness(6, 4, 6, 6) };
        private readonly TextBlock _status = new() { Margin = new Thickness(10, 6, 10, 6), Opacity = 0.7, TextWrapping = TextWrapping.Wrap };
        private readonly DispatcherTimer _rescan = new() { Interval = TimeSpan.FromMinutes(30) };
        private GamesConfig _config;
        private int _generation;

        public Widget(IWidgetContext context)
        {
            _context = context;
            _config = WidgetSettings.Read<GamesConfig>(context.Settings);
            var panel = new StackPanel { Children = { _status, _tiles } };
            View = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = panel };
            _rescan.Tick += (_, _) => Scan();
            _rescan.Start();
            Scan();
        }

        public FrameworkElement View { get; }

        public void ApplySettings(JsonObject settings)
        {
            _config = WidgetSettings.Read<GamesConfig>(settings);
            Scan();
        }

        public void SetPaused(bool paused)
        {
            if (paused) _rescan.Stop();
            else { _rescan.Start(); Scan(); }
        }

        private void Scan()
        {
            var generation = ++_generation;
            var config = _config;
            _status.Text = L.T("Suche installierte Spiele …", "Looking for installed games …");
            Task.Run(() => GameLibrary.Arrange(FindGames(config), config)).ContinueWith(t =>
            {
                if (generation != _generation) return; // a newer scan is running
                if (t.Exception is { } ex)
                {
                    _status.Text = L.T($"Bibliotheken konnten nicht gelesen werden: {ex.InnerException?.Message}",
                        $"Could not read the game libraries: {ex.InnerException?.Message}");
                    _context.Log(_status.Text);
                    return;
                }
                Show(t.Result, config);
            }, TaskScheduler.FromCurrentSynchronizationContext());
        }

        private void Show(List<GameEntry> games, GamesConfig config)
        {
            _tiles.Children.Clear();
            _status.Text = games.Count == 0 ? L.T("Keine installierten Spiele gefunden.", "No installed games found.") : "";
            _status.Visibility = games.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            foreach (var game in games) _tiles.Children.Add(Tile(game, config.ShowCovers));
        }

        private FrameworkElement Tile(GameEntry game, bool showCover)
        {
            var picture = new Border { Width = TileWidth, Height = CoverHeight, CornerRadius = new CornerRadius(5), Background = new SolidColorBrush(Color.FromArgb(0x30, 0, 0, 0)), ClipToBounds = true };
            var image = new Image { Stretch = Stretch.UniformToFill };
            if (showCover && game.Cover is { } cover)
            {
                image.Source = LoadCover(cover);
                picture.Child = image;
            }
            else
            {
                image.Width = image.Height = 40;
                image.Stretch = Stretch.Uniform;
                var source = game.IconSource;
                if (source is not null && File.Exists(source))
                    _context.RequestIcon(source, 64, img => image.Source = img);
                picture.Child = image;
            }
            var title = new TextBlock { Text = game.Name, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(2, 3, 2, 0), FontSize = 11, Width = TileWidth };
            var tile = new StackPanel
            {
                Margin = new Thickness(4),
                Cursor = Cursors.Hand,
                Background = Brushes.Transparent,
                ToolTip = L.T($"{game.Name}\n{game.Store}{(game.LastPlayed is { } lp ? $" · zuletzt gespielt {lp.LocalDateTime:g}" : "")}\nDoppelklick startet",
                    $"{game.Name}\n{game.Store}{(game.LastPlayed is { } last ? $" · last played {last.LocalDateTime:g}" : "")}\nDouble-click to start"),
                Children = { picture, title },
            };
            tile.MouseLeftButtonDown += (_, e) =>
            {
                if (e.ClickCount != 2) return;
                _context.Open(game.Launch);
                e.Handled = true;
            };
            return tile;
        }

        private static BitmapImage? LoadCover(string path)
        {
            try
            {
                var bmp = new BitmapImage();
                bmp.BeginInit();
                bmp.UriSource = new Uri(path);
                bmp.DecodePixelWidth = 300; // tile is 150 DIP; enough for 200 % scaling, small in memory
                bmp.CacheOption = BitmapCacheOption.OnLoad;
                bmp.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
                bmp.EndInit();
                bmp.Freeze();
                return bmp;
            }
            catch (Exception ex) when (ex is IOException or NotSupportedException or UnauthorizedAccessException) { return null; }
        }

        // --- library scanning (background thread) ------------------------------------------------------

        private static IEnumerable<GameEntry> FindGames(GamesConfig config)
        {
            var sources = config.Sources.Select(s => s.ToLowerInvariant()).ToHashSet();
            var games = new List<GameEntry>();
            if (sources.Contains("steam")) games.AddRange(Steam());
            if (sources.Contains("epic")) games.AddRange(Epic());
            if (sources.Contains("gog")) games.AddRange(Gog());
            return games;
        }

        private static IEnumerable<GameEntry> Steam()
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam");
            if (key?.GetValue("SteamPath") is not string steamPath || !Directory.Exists(steamPath)) yield break;
            var vdf = Path.Combine(steamPath, "steamapps", "libraryfolders.vdf");
            var folders = GameLibrary.SteamLibraryFolders(steamPath, File.Exists(vdf) ? File.ReadAllText(vdf) : null);
            var cache = Path.Combine(steamPath, "appcache", "librarycache");
            foreach (var folder in folders)
            {
                var apps = Path.Combine(folder, "steamapps");
                if (!Directory.Exists(apps)) continue;
                foreach (var acf in Directory.EnumerateFiles(apps, "appmanifest_*.acf"))
                {
                    GameEntry? entry = null;
                    try { entry = GameLibrary.FromSteamManifest(File.ReadAllText(acf), id => SteamCover(cache, id)); }
                    catch (IOException) { }
                    if (entry is not null) yield return entry;
                }
            }
        }

        /// <summary>Wide images first (the tile is 460×215-shaped); the 32×32 hashed .jpg next to them is the app icon.</summary>
        private static readonly string[] CoverNames = ["header.jpg", "library_header.jpg", "capsule_616x353.jpg", "library_hero.jpg", "library_600x900.jpg", "library_capsule.jpg"];

        /// <summary>
        /// Steam caches artwork in librarycache\&lt;appid&gt;\ – recent versions in hash-named subfolders
        /// (…\&lt;hash&gt;\library_header.jpg), older ones flat as &lt;appid&gt;_header.jpg.
        /// </summary>
        private static string? SteamCover(string cache, string appId)
        {
            var dir = Path.Combine(cache, appId);
            if (Directory.Exists(dir))
            {
                var files = Directory.EnumerateFiles(dir, "*.jpg", SearchOption.AllDirectories)
                    .ToLookup(f => Path.GetFileName(f), StringComparer.OrdinalIgnoreCase);
                foreach (var name in CoverNames)
                    if (files[name].FirstOrDefault() is { } found) return found;
            }
            var flat = Path.Combine(cache, $"{appId}_header.jpg");
            return File.Exists(flat) ? flat : null; // no artwork: the tile shows a neutral placeholder
        }

        private static IEnumerable<GameEntry> Epic()
        {
            var manifests = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), @"Epic\EpicGamesLauncher\Data\Manifests");
            if (!Directory.Exists(manifests)) yield break;
            foreach (var file in Directory.EnumerateFiles(manifests, "*.item"))
            {
                GameEntry? entry = null;
                try { entry = GameLibrary.FromEpicManifest(File.ReadAllText(file)); }
                catch (IOException) { }
                if (entry is not null) yield return entry;
            }
        }

        private static IEnumerable<GameEntry> Gog()
        {
            using var root = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\WOW6432Node\GOG.com\Games");
            if (root is null) yield break;
            foreach (var id in root.GetSubKeyNames())
            {
                using var game = root.OpenSubKey(id);
                if (game?.GetValue("gameName") is not string name || game.GetValue("exe") is not string exe || !File.Exists(exe)) continue;
                yield return new GameEntry("GOG", id, name, exe, null, exe, null);
            }
        }

        public void Dispose() => _rescan.Stop();
    }
}
