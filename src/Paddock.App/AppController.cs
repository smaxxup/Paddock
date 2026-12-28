using System.Diagnostics;
using System.Windows;
using System.Windows.Threading;
using Paddock.App.Desktop;
using Paddock.App.Dialogs;
using Paddock.App.Paddocks;
using Paddock.App.Infrastructure;
using Paddock.App.Interop;
using Paddock.App.Plugins;
using Paddock.App.Rules;
using Paddock.App.Search;
using Paddock.Core.Config;
using Paddock.Core.Control;
using Paddock.Core.Layout;
using Paddock.Core.Model;
using Paddock.Core.Rules;
using Paddock.Core.Theming;
using Paddock.Plugins;
using System.Text.Json.Nodes;
using MessageBox = System.Windows.MessageBox;

namespace Paddock.App;

/// <param name="DesktopOverride">Test aid: use this folder instead of the user's and public desktop.</param>
/// <param name="DownloadsOverride">Test aid: use this folder for {Downloads}.</param>
/// <param name="OwnDataFolder">--config or portable: not the user's regular Paddock.</param>
/// <param name="WaitForDesktop">Started at logon, possibly before Explorer has created the desktop: wait for it.</param>
public sealed record StartupOptions(
    string ConfigDirectory,
    bool KeepExplorerIcons,
    string? RenderTestDirectory = null,
    int RenderDelaySeconds = 5,
    string? DesktopOverride = null,
    string? DownloadsOverride = null,
    bool WaitForDesktop = false,
    UiLanguage? Language = null,
    bool OwnDataFolder = false);

/// <summary>Owns configuration, desktop integration and all paddock windows.</summary>
internal sealed partial class AppController : IPaddockHost, IDisposable
{
    private readonly StartupOptions _options;
    private readonly ConfigStore _store;
    private readonly Dispatcher _dispatcher = Dispatcher.CurrentDispatcher;
    private readonly DesktopHost _desktop = new();
    private readonly Dictionary<string, PaddockWindow> _windows = [];
    private readonly Dictionary<string, FolderSource> _folderSources = [];
    private readonly PluginRegistry _plugins;
    private readonly Dictionary<string, WidgetContext> _contexts = [];
    private readonly DispatcherTimer _saveTimer, _displayTimer, _cleanupTimer, _configReloadTimer;

    private AppConfig _config = new();
    private bool _maySave; // only what was loaded: never the empty config above, never over a newer version's file
    private List<MonitorInfo> _monitors = [];
    private string _signature = "";
    private MessageWindow? _messages;
    private DesktopGestures? _gestures;
    private FolderSource? _desktopItems;
    private FileSystemWatcher? _configWatcher;
    private SearchWindow? _search;
    private RubberBandWindow? _band;
    private TrayIcon? _tray;
    private bool _quickHidden;
    private bool _widgetsPaused;
    private ResolvedTheme _theme = ThemeResolver.Resolve(new ThemeConfig(), true, null);
    private int _explorerRetries;
    private static readonly TimeSpan DesktopTimeout = TimeSpan.FromSeconds(30);
    private readonly Stopwatch _sinceStart = Stopwatch.StartNew();
    private readonly SemaphoreSlim _moveLock = new(1, 1); // one batch of cleanup moves at a time

    public AppController(StartupOptions options)
    {
        _options = options;
        _store = new ConfigStore(options.ConfigDirectory);
        _plugins = CreatePluginRegistry();
        _saveTimer = Timer(TimeSpan.FromSeconds(1), SaveNow);
        _displayTimer = Timer(TimeSpan.FromMilliseconds(600), ApplyMonitorChange);
        _configReloadTimer = Timer(TimeSpan.FromMilliseconds(500), ReloadConfigFromDisk);
        _cleanupTimer = new DispatcherTimer();
        _cleanupTimer.Tick += (_, _) => RunAutoCleanup();
    }

    private static DispatcherTimer Timer(TimeSpan interval, Action action)
    {
        var t = new DispatcherTimer { Interval = interval };
        t.Tick += (_, _) => { t.Stop(); action(); };
        return t;
    }

    private static void Restart(DispatcherTimer t) { t.Stop(); t.Start(); }

    // --- lifecycle -------------------------------------------------------------------------------------

    public void Start()
    {
        var startup = new StartupTimer();
        // Cache is not worth roaming with the profile; portable and --config setups keep it beside their data.
        IconCache.Configure(string.Equals(Path.GetFullPath(_options.ConfigDirectory), Path.GetFullPath(ConfigStore.DefaultDirectory), StringComparison.OrdinalIgnoreCase)
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Paddock", "icons")
            : Path.Combine(_options.ConfigDirectory, "cache", "icons"));
        KnownFolders.RegisterAll();
        if (_options.DownloadsOverride is { } downloads) Core.PathExpander.Register("Downloads", downloads);
        DarkMode.Init();
        SystemTheme.Changed += () => _dispatcher.BeginInvoke(() => ApplyTheme());
        var firstRun = !File.Exists(_store.ConfigPath);
        _config = _store.Load(out var warning);
        _maySave = true;
        ApplyLanguage();
        startup.Mark(L.T("Konfiguration", "configuration"));
        Log.Info(L.T($"Paddock {typeof(AppController).Assembly.GetName().Version} gestartet, Konfiguration: {_store.ConfigPath}",
            $"Paddock {typeof(AppController).Assembly.GetName().Version} started, configuration: {_store.ConfigPath}"));

        if (_options.WaitForDesktop)
        {
            WaitForDesktop();
            startup.Mark(L.T("Warten auf Explorer", "waiting for Explorer"));
        }

        _messages = new MessageWindow();
        _messages.ExplorerRestarted += OnExplorerRestarted;
        _messages.DisplayChanged += () => Restart(_displayTimer);
        Microsoft.Win32.SystemEvents.DisplaySettingsChanged += (_, _) => _dispatcher.BeginInvoke(() => Restart(_displayTimer));

        if (!_desktop.Refresh()) Log.Warn(L.T("Desktop-Fenster von Explorer nicht gefunden, nutze BottomMost-Modus.",
            "Explorer's desktop window not found, using BottomMost mode."));
        ApplyIconHiding();

        startup.Mark("Explorer");

        _desktopItems = new FolderSource(_options.DesktopOverride is { } d ? [d] : FolderSource.DesktopFolders());
        _desktopItems.Changed += RefreshItems;
        startup.Mark(L.T("Desktop lesen", "read desktop"));

        _monitors = MonitorService.GetMonitors();
        _theme = ResolveTheme();
        ApplyWindowOrderLog();
        BuildWindows(startup);
        if (warning is not null) Log.Warn(warning);
        // Logged once the dispatcher is idle, i.e. after the first frame with names and (cached) icons.
        _dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, () => Log.Info(startup.Summary()));

        // Render test: windows only; no global hooks, hotkeys or tray that would interfere with a running instance.
        if (_options.RenderTestDirectory is not null)
        {
            if (Environment.GetEnvironmentVariable(ControlProtocol.PipeOverrideVariable) is not null) StartControlServer(); // pipe tests
            WatchConfigFile();
            return;
        }

        _gestures = new DesktopGestures(_desktop);
        _gestures.DesktopDoubleClick += () => { if (_config.Settings.QuickHideOnDoubleClick) ToggleQuickHide(); };
        _band = new RubberBandWindow();
        _gestures.DragUpdated += rect => _band.ShowAt(rect);
        _gestures.DragCompleted += rect => _dispatcher.BeginInvoke(() => CreatePaddockAt(rect));
        ApplyGestureSettings();
        _gestures.Start();
        StartProfileAndGamingWatch();

        RenewSearchWindow();
        RegisterHotkeys();
        BuildTray();
        WatchConfigFile();
        ScheduleCleanup();
        ScheduleUpdateCheck();
        StartControlServer();
        Task.Run(() => Autostart.UpdateEntries(_options.OwnDataFolder));

        if (warning is not null) _tray?.Notify("Paddock", warning, System.Windows.Forms.ToolTipIcon.Warning);
        else if (firstRun) OfferImportOnFirstRun();
        _dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, OfferIntactBroken); // the paddocks are visible by then
    }

    public void Dispose()
    {
        SaveNow();
        WindowOrderLog.SetEnabled(false);
        StopProfileAndGamingWatch();
        foreach (var t in new[] { _saveTimer, _displayTimer, _cleanupTimer, _configReloadTimer }) t.Stop();
        _configWatcher?.Dispose();
        _gestures?.Dispose();
        CloseWindows();
        foreach (var s in _folderSources.Values) s.Dispose();
        _desktopItems?.Dispose();
        _messages?.Dispose();
        _desktop.Dispose(); // shows Explorer's icons again
        _tray?.Dispose();
        _band?.Close();
        _control?.Dispose();
        _search?.Close();
        Log.Info(L.T("Paddock beendet.", "Paddock ended."));
    }

    /// <summary>Test aid (--render-test DIR): writes each paddock's rendered content to a PNG, without screen capture.</summary>
    public void RenderPaddocksTo(string directory)
    {
        Directory.CreateDirectory(directory);
        foreach (var w in _windows.Values)
        {
            var root = (FrameworkElement)w.Content;
            var dpi = System.Windows.Media.VisualTreeHelper.GetDpi(root);
            var bmp = new System.Windows.Media.Imaging.RenderTargetBitmap(
                (int)Math.Ceiling(root.ActualWidth * dpi.DpiScaleX), (int)Math.Ceiling(root.ActualHeight * dpi.DpiScaleY),
                dpi.PixelsPerInchX, dpi.PixelsPerInchY, System.Windows.Media.PixelFormats.Pbgra32);
            bmp.Render(root);
            var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
            encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bmp));
            var name = string.Concat(w.ViewModel.Title.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c));
            using var file = File.Create(Path.Combine(directory, $"{name}.png"));
            encoder.Save(file);
            var missing = w.ViewModel.Items.Where(i => i.Icon is null).Select(i => i.Item.Extension is { Length: > 0 } e ? e : i.Item.Kind.ToString()).ToList();
            Log.Info($"render-test: {w.ViewModel.Title} {root.ActualWidth:0}x{root.ActualHeight:0} DIP, {w.ViewModel.Items.Count} Elemente, " +
                     $"ohne Icon: {missing.Count} [{string.Join(",", missing.Distinct().Take(10))}]");
        }
    }

    /// <summary>Last resort from crash handlers: make sure the user gets their desktop icons back.</summary>
    public void EmergencyRestore()
    {
        try { _desktop.RestoreIcons(); } catch { /* nothing left to do */ }
    }

    // --- windows ---------------------------------------------------------------------------------------

    private void BuildWindows(StartupTimer? startup = null)
    {
        CloseWindows();
        _plugins.Refresh(_config); // the paddocks decide which bundled plugins are needed
        startup?.Mark("Plugins");
        var rects = LayoutResolver.Resolve(_config, _monitors, out _signature);
        // Windows are filled first and shown afterwards (ApplyVisibility), so paddocks never appear empty.
        foreach (var paddock in _config.Paddocks)
        {
            CreateWindow(paddock, rects[paddock.Id], show: false);
            startup?.Mark($"Paddock \"{paddock.Title}\"");
        }
        RefreshItems();
        // Start loading the icons of expanded paddocks now; they load on worker threads while the windows are shown.
        foreach (var item in _windows.Values.Where(w => w.ViewModel.ShowContent).SelectMany(w => w.ViewModel.Items)) _ = item.Icon;
        startup?.Mark(L.T("Elemente zuordnen", "assign items"));
        ApplyVisibility();
        startup?.Mark(L.T("Einblenden", "show"));
        LogWindowSetup("windows built");
    }

    /// <param name="show">False: only position it (and its monitor scale, needed for icon sizes); ApplyVisibility shows it.</param>
    private PaddockWindow CreateWindow(PaddockConfig paddock, PixelRect rect, bool show = true)
    {
        var vm = new PaddockViewModel(paddock, _theme);
        if (paddock.Kind == PaddockKind.Plugin) AttachPlugin(vm);
        var window = new PaddockWindow(vm, this);
        _windows[paddock.Id] = window;
        if (show) window.Show();
        window.PlaceAt(rect);
        // WPF may re-apply its own bounds during Show; position once more after layout.
        _dispatcher.BeginInvoke(DispatcherPriority.Loaded, () => window.PlaceAt(window.Rect));
        window.Closed += (_, _) =>
        {
            vm.AttachWidget(null); // stops the widget's timers/requests
            // Explorer restarts destroy owned windows together with their owner.
            if (_windows.TryGetValue(paddock.Id, out var current) && current == window) _windows.Remove(paddock.Id);
        };
        return window;
    }

    private void CloseWindows()
    {
        foreach (var w in _windows.Values.ToList()) w.Close();
        _windows.Clear();
    }

    // --- theme -------------------------------------------------------------------------------------------

    private ResolvedTheme ResolveTheme() => ThemeResolver.Resolve(_config.Settings.Theme, SystemTheme.IsDark, SystemTheme.AccentColor);

    /// <summary>Re-applies colours after a settings change or a Windows mode/accent switch.</summary>
    private void ApplyTheme(bool force = false)
    {
        var theme = ResolveTheme();
        if (!force && theme == _theme) return;
        _theme = theme;
        foreach (var w in _windows.Values)
        {
            w.ViewModel.ApplyTheme(theme);
            if (w.ViewModel.IsPlugin) AttachPlugin(w.ViewModel); // widgets get their brushes at creation
        }
    }

    public void EditPaddockColors(PaddockViewModel paddock)
    {
        void Preview() => paddock.ColorChanged();
        if (ColorEditorWindow.EditPaddock(paddock.Config, _theme, Preview)) PaddockColorsChanged(paddock);
    }

    public void PaddockColorsChanged(PaddockViewModel paddock)
    {
        paddock.ColorChanged();
        if (paddock.IsPlugin) AttachPlugin(paddock); // text colour reaches widgets at creation
        SaveSoon();
    }

    private void EditAppearance()
    {
        // Preview re-applies live; on cancel the dialog restores the values and we apply once more.
        var saved = ColorEditorWindow.EditGlobal(_config.Settings.Theme, _theme.IsDark, () => ApplyTheme(force: true));
        ApplyTheme(force: true);
        if (saved) SaveSoon();
    }

    // --- plugins -----------------------------------------------------------------------------------------

    public IReadOnlyList<(string Id, string Name)> AvailablePlugins =>
        _plugins.All.OrderBy(p => p.DisplayName, StringComparer.CurrentCultureIgnoreCase).Select(p => (p.Id, p.DisplayName)).ToList();

    private void AttachPlugin(PaddockViewModel vm)
    {
        var paddock = vm.Config;
        var plugin = _plugins.Find(paddock.PluginId);
        if (plugin is null)
        {
            var reason = _plugins.MissingText(paddock.PluginId);
            Log.Info(L.T($"Widget in \"{paddock.Title}\" läuft nicht: {reason.Replace('\n', ' ')}",
                $"Widget in \"{paddock.Title}\" is not running: {reason.Replace('\n', ' ')}"));
            vm.AttachWidget(null, PluginMessage(reason));
            return;
        }
        // Secrets typed into config.json by hand (or from older versions) get encrypted on first use.
        if (Secrets.ProtectFields(paddock.PluginSettings ??= [], plugin.SecretSettings)) SaveSoon();
        var dataDir = Path.Combine(_options.ConfigDirectory, "plugin-data", paddock.Id);
        Directory.CreateDirectory(dataDir);
        var theme = new WidgetTheme(vm.Foreground, vm.Accent, vm.Muted);
        var context = new WidgetContext(plugin.Id, (JsonObject)(paddock.PluginSettings ??= []).DeepClone(), dataDir, theme,
            save: s => { paddock.PluginSettings = (JsonObject)s.DeepClone(); SaveSoon(); },
            notify: (t, x) => _tray?.Notify(t, x));
        try
        {
            var widget = plugin.Create(context);
            _contexts[paddock.Id] = context;
            vm.AttachWidget(widget);
            if (_widgetsPaused) widget.SetPaused(true);
        }
        catch (Exception ex)
        {
            Log.Error(L.T($"Plugin {plugin.Id} konnte nicht starten", $"Plugin {plugin.Id} could not start"), ex);
            vm.AttachWidget(null, PluginMessage($"{plugin.DisplayName}: {ex.Message}"));
        }
    }

    private static FrameworkElement PluginMessage(string text) =>
        new System.Windows.Controls.TextBlock { Text = text, Margin = new Thickness(10), TextWrapping = TextWrapping.Wrap, Opacity = 0.75 };

    public void EditPlugin(PaddockViewModel paddock)
    {
        var plugin = _plugins.Find(paddock.Config.PluginId);
        if (plugin is null) { ShowSettings(plugins: true); return; } // switched off or missing: that is where to fix it
        var current = (JsonObject)(paddock.Config.PluginSettings ?? []).DeepClone();
        JsonObject? result;
        try
        {
            if (plugin.HasSettingsDialog) result = plugin.EditSettings(current, null); // null = cancelled
            else
            {
                var editor = new PluginSettingsWindow(L.T($"{plugin.DisplayName} – Einstellungen", $"{plugin.DisplayName} – Settings"),
                    string.IsNullOrWhiteSpace(plugin.SettingsHelp) ? plugin.Description : plugin.SettingsHelp, current, plugin.SecretSettings);
                result = editor.ShowDialog() == true ? editor.Result : null;
            }
        }
        catch (Exception ex)
        {
            Log.Error(L.T($"Einstellungen von {plugin.Id}", $"Settings of {plugin.Id}"), ex);
            return;
        }
        if (result is null) return;

        Secrets.ProtectFields(result, plugin.SecretSettings);
        paddock.Config.PluginSettings = result;
        if (paddock.Widget is { } widget && _contexts.TryGetValue(paddock.Id, out var ctx))
        {
            ctx.Replace((JsonObject)result.DeepClone());
            try { widget.ApplySettings((JsonObject)result.DeepClone()); }
            catch (Exception ex) { Log.Error($"Plugin {plugin.Id}: ApplySettings", ex); AttachPlugin(paddock); }
        }
        else AttachPlugin(paddock);
        SaveSoon();
    }

    public void CreatePluginPaddock(string pluginId, PixelRect? near)
    {
        var plugin = _plugins.Find(pluginId);
        if (plugin is null) return;
        var paddock = new PaddockConfig
        {
            Kind = PaddockKind.Plugin,
            PluginId = plugin.Id,
            Title = plugin.DisplayName,
            PluginSettings = plugin.CreateDefaultSettings(),
        };
        AddPaddock(paddock, near is { } n ? PlaceBeside(n) : DefaultRectAtCursor());
        EditPlugin(_windows[paddock.Id].ViewModel);
    }

    private void RefreshItems()
    {
        if (_desktopItems is null) return;
        var items = _desktopItems.Items;
        var map = AssignmentResolver.Resolve(items, _config.Paddocks, _config.Rules, DateTime.UtcNow);
        foreach (var w in _windows.Values)
        {
            var vm = w.ViewModel;
            var iconSize = IconPixelSize(IconSizeFor(vm), w.MonitorScale);
            switch (vm.Kind)
            {
                case PaddockKind.Items:
                    vm.SetItems(map.GetValueOrDefault(vm.Id) ?? [], iconSize);
                    break;
                case PaddockKind.Folder:
                    var source = FolderSourceFor(vm);
                    vm.SetItems(source is null ? [] : AssignmentResolver.Sort(source.Items.ToList(), vm.Config), iconSize);
                    break;
            }
        }

        // Forget explicit entries for files that were deleted/renamed outside Paddock.
        if (AssignmentResolver.PruneMissing(_config.Paddocks, items.Select(i => i.Path).ToHashSet(DesktopItem.PathComparer), _desktopItems.ReadFolders) > 0)
            SaveSoon();
    }

    /// <summary>
    /// Icons are displayed at IconSize DIP = IconSize × scale real pixels on the paddock's monitor. Request exactly
    /// that size (like Explorer does) so the bitmap is drawn 1:1 – any resampling makes the edges soft or jagged.
    /// </summary>
    private static int IconPixelSize(int sizeDip, double monitorScale) => Math.Clamp((int)Math.Round(sizeDip * monitorScale), 16, 256);

    private FolderSource? FolderSourceFor(PaddockViewModel vm)
    {
        var folder = vm.CurrentFolder;
        if (_folderSources.TryGetValue(vm.Id, out var existing))
        {
            if (folder is not null && existing.IsFor(folder)) return existing;
            existing.Dispose();
            _folderSources.Remove(vm.Id);
        }
        if (folder is null) return null;
        var source = new FolderSource([folder]);
        source.Changed += RefreshItems;
        _folderSources[vm.Id] = source;
        return source;
    }

    // --- Explorer restart / monitors -----------------------------------------------------------------------

    /// <summary>
    /// Blocks until Explorer's desktop is there (nothing of Paddock is visible yet). Without it the paddocks would
    /// have no desktop to attach to and Explorer's icons would stay visible.
    /// </summary>
    private void WaitForDesktop()
    {
        var waited = Stopwatch.StartNew();
        while (!_desktop.IsExplorerReady() && waited.Elapsed < DesktopTimeout) Thread.Sleep(50);
    }

    private void OnExplorerRestarted()
    {
        // At logon the first TaskbarCreated may arrive after Paddock has attached itself: nothing to rebuild then.
        if (_options.WaitForDesktop && _sinceStart.Elapsed < TimeSpan.FromMinutes(1) && _desktop.IsAttached) return;
        Log.Info(L.T("Explorer wurde neu gestartet, verbinde neu.", "Explorer was restarted, reconnecting."));
        _explorerRetries = 0;
        TryReattach();
    }

    private void TryReattach()
    {
        if (_desktop.Refresh())
        {
            ApplyIconHiding();
            BuildWindows();
            return;
        }
        if (++_explorerRetries > 40) { Log.Warn(L.T("Desktop nach Explorer-Neustart nicht gefunden.", "Desktop not found after Explorer restart.")); BuildWindows(); return; }
        var retry = Timer(TimeSpan.FromMilliseconds(500), TryReattach);
        retry.Start();
    }

    private void ApplyMonitorChange()
    {
        var monitors = MonitorService.GetMonitors();
        if (monitors.Count == 0) return;
        _monitors = monitors;
        var rects = LayoutResolver.Resolve(_config, _monitors, out var signature);
        if (signature != _signature) Log.Info(L.T($"Monitor-Setup gewechselt: {MonitorSignature.Describe(_monitors)}",
            $"Monitor setup changed: {MonitorSignature.Describe(_monitors)}"));
        _signature = signature;
        foreach (var (id, w) in _windows)
            if (rects.TryGetValue(id, out var r)) w.PlaceAt(r);
        RefreshItems();
        LogWindowSetup("display change");
    }

    private void ApplyWindowOrderLog()
    {
        if (WindowOrderLog.Enabled == _config.Settings.LogWindowOrder) return;
        WindowOrderLog.SetEnabled(_config.Settings.LogWindowOrder);
        LogWindowSetup("start");
    }

    private void LogWindowSetup(string cause) => WindowOrderLog.Setup(cause, _config.Settings.AttachMode.ToString(), DesktopHostWindow, _monitors);

    // --- IPaddockHost ----------------------------------------------------------------------------------------

    public AppSettings Settings => _config.Settings;

    private static readonly int[] IconSteps = [24, 32, 40, 48, 64, 80, 96, 128, 160, 256];

    public int IconSizeDip => _config.Settings.IconSize > 0 ? _config.Settings.IconSize : ExplorerSettings.DesktopIconSize();

    private const int RowIconSizeDip = 20;

    public int IconSizeFor(PaddockViewModel paddock) => paddock.ShowAsList ? RowIconSizeDip : paddock.Config.IconSize is > 0 and var own ? own : IconSizeDip;

    public void StepIconSize(PaddockViewModel paddock, int direction)
    {
        var current = IconSizeFor(paddock);
        var next = direction > 0
            ? IconSteps.FirstOrDefault(s => s > current, IconSteps[^1])
            : IconSteps.LastOrDefault(s => s < current, IconSteps[0]);
        SetPaddockIconSize(paddock, next);
    }

    public void SetPaddockIconSize(PaddockViewModel paddock, int? size)
    {
        if (paddock.ShowAsList) return; // rows have a fixed size
        if (paddock.Config.IconSize == size) return;
        paddock.Config.IconSize = size;
        if (_windows.TryGetValue(paddock.Id, out var w)) w.ApplySettings();
        RefreshItems(); // reloads icons in the matching pixel size
        SaveSoon();
    }

    public IReadOnlyList<MonitorInfo> Monitors => _monitors;

    public IntPtr DesktopHostWindow =>
        _config.Settings.AttachMode == AttachMode.Desktop && _desktop.IsAvailable ? _desktop.HostWindow : IntPtr.Zero;

    public PixelRect ConstrainRect(string paddockId, PixelRect rect, bool resizing, bool snap)
    {
        // Moving: the monitor under the paddock's centre (so it can be dragged across monitors).
        // Resizing: the monitor of the fixed top-left corner.
        var monitor = resizing ? LayoutResolver.MonitorAt(rect.X, rect.Y, _monitors) : LayoutResolver.MonitorAt(rect.CenterX, rect.CenterY, _monitors);
        var area = monitor.WorkArea;
        if (snap)
        {
            area = UsableArea(monitor);
            var others = _windows.Where(kv => kv.Key != paddockId && kv.Value.IsVisible).Select(kv => kv.Value.Rect);
            var grid = (int)Math.Max(1, _config.Settings.SnapGrid * monitor.DpiScale);
            var threshold = (int)(10 * monitor.DpiScale);
            var gap = (int)(Math.Max(0, _config.Settings.PaddockSpacing) * monitor.DpiScale);
            if (resizing)
            {
                var s = LayoutResolver.Snap(rect, others, grid, threshold, gap, area);
                rect = rect with { Width = Math.Max(1, s.Right - rect.X), Height = Math.Max(1, s.Bottom - rect.Y) };
            }
            else rect = LayoutResolver.SnapPosition(rect, others, grid, threshold, gap, area);
        }

        return resizing ? LayoutResolver.ClampResize(rect, area, monitor.DpiScale) : LayoutResolver.ClampInto(rect, area, monitor.DpiScale);
    }

    public PixelRect FitHeight(string paddockId, PixelRect rect, int height)
    {
        var monitor = LayoutResolver.MonitorAt(rect.CenterX, rect.CenterY, _monitors);
        return LayoutResolver.FitHeight(rect, height, _windows.Where(kv => kv.Key != paddockId && kv.Value.IsVisible).Select(kv => kv.Value.Rect),
            UsableArea(monitor), (int)(Math.Max(0, _config.Settings.PaddockSpacing) * monitor.DpiScale), monitor.DpiScale);
    }

    private PixelRect UsableArea(MonitorInfo monitor) =>
        LayoutResolver.Inset(monitor.WorkArea, (int)(_config.Settings.ScreenMargin * monitor.DpiScale));

    public void PlacementChanged(PaddockViewModel paddock, PixelRect rect)
    {
        LayoutResolver.Store(_config, _signature, paddock.Id, LayoutResolver.FromPixels(rect, _monitors), MonitorSignature.Describe(_monitors));
        RefreshItems(); // moved to a monitor with another scale → icons in the new pixel size
        // The paddocks above may have more or less room now. Fitting never moves a top edge, so this settles at once.
        foreach (var (id, window) in _windows)
            if (id != paddock.Id) window.QueueFitHeight();
        SaveSoon();
    }

    public void ConfigChanged(PaddockViewModel paddock, bool reassignItems)
    {
        if (paddock.Config.IsCatchAll)
            foreach (var other in _config.Paddocks.Where(f => f != paddock.Config)) other.IsCatchAll = false;
        if (reassignItems) RefreshItems();
        SaveSoon();
    }

    public void OpenItem(PaddockViewModel paddock, ItemViewModel item, bool reveal)
    {
        if (reveal) { Shell.RevealInExplorer(item.Path); return; }
        if (paddock.Kind == PaddockKind.Folder && item.Item.Kind == ItemKind.Folder)
        {
            paddock.NavigateInto(item.Path);
            RefreshItems();
            return;
        }
        Shell.Open(item.Path);
    }

    public void DropPaths(PaddockViewModel target, IReadOnlyList<string> paths, string? beforePath, bool copy)
    {
        if (target.Kind == PaddockKind.Folder && target.CurrentFolder is { } folder)
        {
            var incoming = paths.Where(p => !DesktopItem.PathComparer.Equals(Path.GetDirectoryName(p), folder)).ToList();
            if (incoming.Count > 0) FileOps.Transfer(incoming, folder, copy);
            _folderSources.GetValueOrDefault(target.Id)?.Reload();
            RefreshItems();
            return;
        }
        if (target.Kind != PaddockKind.Items || _desktopItems is null) return;

        var desktopFolders = _desktopItems.Folders;
        var userDesktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
        var assign = new List<string>();
        foreach (var path in paths)
        {
            var onDesktop = desktopFolders.Any(d => DesktopItem.PathComparer.Equals(Path.GetDirectoryName(path), d));
            if (onDesktop && !copy) assign.Add(path); // just re-sorting: no file operation at all
            else assign.AddRange(FileOps.Transfer([path], userDesktop, copy));
        }
        foreach (var p in assign) AssignmentResolver.AssignExplicit(_config.Paddocks, p, target.Id, beforePath);
        _desktopItems.Reload();
        RefreshItems();
        SaveSoon();
    }

    public void RemoveFromPaddock(PaddockViewModel paddock, IReadOnlyList<string> paths)
    {
        var catchAll = _config.Paddocks.FirstOrDefault(f => f.IsCatchAll && f.Kind == PaddockKind.Items);
        foreach (var p in paths)
        {
            if (catchAll is not null) AssignmentResolver.AssignExplicit(_config.Paddocks, p, catchAll.Id);
            else paddock.Config.Items.RemoveAll(x => DesktopItem.PathComparer.Equals(x, p));
        }
        if (catchAll is null)
            _tray?.Notify("Paddock", L.T("Es gibt kein Sammel-Paddock. Elemente, die eine Regel diesem Paddock zuordnet, bleiben hier.",
                "There is no catch-all paddock. Items that a rule assigns to this paddock stay here."));
        RefreshItems();
        SaveSoon();
    }

    public void SelectionStarted(PaddockViewModel paddock)
    {
        foreach (var w in _windows.Values.Where(w => w.ViewModel != paddock)) w.ClearSelection();
    }

    public void DeleteItems(IReadOnlyList<string> paths, bool permanently)
    {
        FileOps.Delete(paths, permanently);
        _desktopItems?.Reload();
        foreach (var s in _folderSources.Values) s.Reload();
        RefreshItems(); // also prunes explicit assignments of deleted files
    }

    public void RenameItem(PaddockViewModel paddock, ItemViewModel item)
    {
        var oldName = Path.GetFileName(item.Path);
        var newName = InputDialog.Ask(L.T("Umbenennen", "Rename"), L.T("Neuer Name:", "New name:"), oldName)?.Trim();
        if (string.IsNullOrEmpty(newName) || newName == oldName) return;
        if (newName.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
        {
            MessageBox.Show(L.T("Der Name enthält ungültige Zeichen: \\ / : * ? \" < > |", "The name contains invalid characters: \\ / : * ? \" < > |"), "Paddock", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        var target = Path.Combine(Path.GetDirectoryName(item.Path)!, newName);
        try
        {
            if (Directory.Exists(item.Path)) Directory.Move(item.Path, target);
            else File.Move(item.Path, target);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            MessageBox.Show(L.T($"Umbenennen fehlgeschlagen:\n{ex.Message}", $"Renaming failed:\n{ex.Message}"), "Paddock", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        // Keep a manually sorted item in its paddock under the new name.
        foreach (var f in _config.Paddocks)
        {
            var idx = f.Items.FindIndex(p => DesktopItem.PathComparer.Equals(p, item.Path));
            if (idx >= 0) f.Items[idx] = target;
        }
        _desktopItems?.Reload();
        _folderSources.GetValueOrDefault(paddock.Id)?.Reload();
        RefreshItems();
        SaveSoon();
    }

    public void ChooseFolder(PaddockViewModel paddock)
    {
        var folder = PickFolder(paddock.ExpandedFolderPath);
        if (folder is null) return;
        paddock.Config.FolderPath = folder;
        paddock.ResetFolder();
        if (paddock.Title is "Neues Paddock" or "New paddock" or "Ordner" or "Folder") paddock.Title = Path.GetFileName(folder.TrimEnd('\\')) is { Length: > 0 } n ? n : folder;
        RefreshItems();
        SaveSoon();
    }

    private static string? PickFolder(string? initial)
    {
        using var dialog = new System.Windows.Forms.FolderBrowserDialog
        {
            Description = L.T("Ordner für das Paddock wählen", "Choose the folder for the paddock"),
            UseDescriptionForTitle = true,
            InitialDirectory = initial ?? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
        };
        return dialog.ShowDialog() == System.Windows.Forms.DialogResult.OK ? dialog.SelectedPath : null;
    }

    public void CreatePaddock(PaddockKind kind, PixelRect? near)
    {
        var rect = near is { } n ? PlaceBeside(n) : DefaultRectAtCursor();
        CreatePaddock(kind, rect, title: null);
    }

    private void CreatePaddockAt(PixelRect rect)
    {
        var name = InputDialog.Ask(L.T("Neues Paddock", "New paddock"), L.T("Name des neuen Paddocks:", "Name of the new paddock:"), L.T("Neues Paddock", "New paddock"));
        if (name is null) return;
        CreatePaddock(PaddockKind.Items, rect, string.IsNullOrWhiteSpace(name) ? L.T("Neues Paddock", "New paddock") : name.Trim());
    }

    private void CreatePaddock(PaddockKind kind, PixelRect rect, string? title)
    {
        var paddock = new PaddockConfig { Kind = kind, Title = title ?? (kind == PaddockKind.Folder ? L.T("Ordner", "Folder") : L.T("Neues Paddock", "New paddock")) };
        if (kind == PaddockKind.Folder)
        {
            var folder = PickFolder(null);
            if (folder is null) return;
            paddock.FolderPath = folder;
            paddock.Title = Path.GetFileName(folder.TrimEnd('\\')) is { Length: > 0 } n ? n : folder;
        }
        AddPaddock(paddock, rect);
    }

    private void AddPaddock(PaddockConfig paddock, PixelRect rect)
    {
        var monitor = LayoutResolver.MonitorAt(rect.CenterX, rect.CenterY, _monitors);
        rect = LayoutResolver.ClampInto(rect, UsableArea(monitor), monitor.DpiScale);
        _config.Paddocks.Add(paddock);
        LayoutResolver.Store(_config, _signature, paddock.Id, LayoutResolver.FromPixels(rect, _monitors), MonitorSignature.Describe(_monitors));
        AddToActiveProfile(paddock.Id);
        CreateWindow(paddock, rect);
        RefreshItems();
        SaveSoon();
    }

    private PixelRect PlaceBeside(PixelRect r)
    {
        var monitor = LayoutResolver.MonitorAt(r.CenterX, r.CenterY, _monitors);
        var spacing = _config.Settings.PaddockSpacing;
        var gap = (int)((spacing > 0 ? spacing : 12) * monitor.DpiScale);
        var right = r with { X = r.Right + gap };
        return right.Right <= UsableArea(monitor).Right ? right : r with { Y = r.Bottom + gap };
    }

    private PixelRect DefaultRectAtCursor()
    {
        Native.GetCursorPos(out var pt);
        var m = LayoutResolver.MonitorAt(pt.X, pt.Y, _monitors);
        var w = (int)(320 * m.DpiScale);
        var h = (int)(240 * m.DpiScale);
        return new PixelRect(pt.X - w / 2, pt.Y - h / 2, w, h);
    }

    public void DeletePaddock(PaddockViewModel paddock)
    {
        var text = paddock.Kind == PaddockKind.Items
            ? L.T($"Paddock \"{paddock.Title}\" löschen?\n\nDie Dateien bleiben auf dem Desktop und erscheinen wieder im Sammel-Paddock.",
                $"Delete paddock \"{paddock.Title}\"?\n\nThe files stay on the desktop and appear in the catch-all paddock again.")
            : L.T($"Paddock \"{paddock.Title}\" löschen? Es werden keine Dateien gelöscht.", $"Delete paddock \"{paddock.Title}\"? No files are deleted.");
        if (MessageBox.Show(text, "Paddock", MessageBoxButton.OKCancel, MessageBoxImage.Question) != MessageBoxResult.OK) return;

        _config.Paddocks.Remove(paddock.Config);
        foreach (var profile in _config.LayoutProfiles.Values) profile.Placements.Remove(paddock.Id);
        foreach (var rule in _config.Rules.Where(r => r.TargetPaddockId == paddock.Id))
        {
            rule.Enabled = false; // keep the rule for the user, but it has no target anymore
            rule.TargetPaddockId = null;
        }
        if (_windows.Remove(paddock.Id, out var window))
        {
            window.Close(); // Closed handler disposes the widget
            foreach (var other in _windows.Values) other.QueueFitHeight(); // room for paddocks with automatic height
        }
        if (_folderSources.Remove(paddock.Id, out var src)) src.Dispose();
        RefreshItems();
        SaveSoon();
    }

    // --- hide/show, search, hotkeys ------------------------------------------------------------------------

    private void ToggleQuickHide()
    {
        _quickHidden = !_quickHidden;
        ApplyVisibility();
    }

    private IEnumerable<SearchResult> SearchItems() =>
        _windows.Values
            .Where(w => w.ViewModel.IsItems)
            .SelectMany(w => w.ViewModel.Items.Select(i => new SearchResult(i, w.ViewModel.Title)));

    /// <summary>Its texts are fixed once it exists.</summary>
    private void RenewSearchWindow()
    {
        _search?.Close();
        _search = new SearchWindow(SearchItems);
    }

    private void RegisterHotkeys()
    {
        if (_messages is null) return;
        _messages.UnregisterAllHotkeys();
        var errors = new[]
        {
            _messages.RegisterHotkey(_config.Settings.SearchHotkey, () => _search?.Toggle()),
            _messages.RegisterHotkey(_config.Settings.QuickHideHotkey, ToggleQuickHide),
        }.Concat(_config.Profiles.Where(p => !string.IsNullOrWhiteSpace(p.Hotkey))
            .Select(p => _messages.RegisterHotkey(p.Hotkey!, () => SelectProfile(p.Name))))
        .Where(e => e is not null).ToList();
        foreach (var e in errors) Log.Warn(e!);
        if (errors.Count > 0) _tray?.Notify("Paddock", string.Join("\n", errors), System.Windows.Forms.ToolTipIcon.Warning);
    }

    // --- rules & cleanup -----------------------------------------------------------------------------------

    private (IReadOnlyList<RuleSummaryRow>, IReadOnlyList<RuleMatch>) ComputeRules()
    {
        var now = DateTime.UtcNow;
        var desktop = _desktopItems?.Items ?? [];
        var explicitPaths = _config.Paddocks.SelectMany(f => f.Items).ToHashSet(DesktopItem.PathComparer);
        var summary = new List<RuleSummaryRow>();
        var moves = new List<RuleMatch>();

        foreach (var rule in _config.Rules)
        {
            if (!rule.Enabled) { summary.Add(new(rule.Name, L.T(" – deaktiviert", " – disabled"))); continue; }
            if (rule.Action == RuleAction.AssignToPaddock)
            {
                var target = _config.Paddocks.FirstOrDefault(f => f.Id == rule.TargetPaddockId)?.Title ?? "?";
                var count = desktop.Count(i => !explicitPaths.Contains(i.Path) && RuleEngine.FirstAssignRule(_config.Rules, i, now) == rule);
                summary.Add(new(rule.Name, L.T($" – zeigt {count} Element(e) in \"{target}\"", $" – shows {count} item(s) in \"{target}\"")));
            }
            else
            {
                var found = RuleEngine.PreviewMoves(rule, SourceItems(rule), now);
                moves.AddRange(found);
                summary.Add(new(rule.Name, L.T($" – {found.Count} Element(e) zum Verschieben{(rule.AutoApply ? " (automatisch)" : "")}",
                    $" – {found.Count} item(s) to move{(rule.AutoApply ? " (automatic)" : "")}")));
            }
        }
        return (summary, moves);
    }

    public void EditFileTypes(PaddockViewModel paddock)
    {
        var titles = _config.Paddocks.ToDictionary(f => f.Id, f => f.Title);
        var takenBy = FileTypeRules.TakenByOthers(_config.Rules, paddock.Id)
            .Where(t => titles.ContainsKey(t.Value))
            .ToDictionary(t => t.Key, t => titles[t.Value], StringComparer.OrdinalIgnoreCase);
        var dialog = new FileTypesWindow(paddock.Title, FileTypeRules.Selected(_config.Rules, paddock.Id), takenBy,
            FileTypeRules.HasOtherRules(_config.Rules, paddock.Id));
        if (dialog.ShowDialog() != true) return;

        // config.json may have been reloaded while the dialog was open: apply to the current configuration.
        if (_config.Paddocks.FirstOrDefault(f => f.Id == paddock.Id) is not { } target) return;
        if (!FileTypeRules.Apply(_config.Rules, target, dialog.Result)) return;
        RefreshItems();
        SaveSoon();
    }

    private IEnumerable<DesktopItem> SourceItems(RuleConfig rule) =>
        string.IsNullOrWhiteSpace(rule.SourceFolder)
            ? _desktopItems?.Items ?? []
            : FolderSource.Enumerate(Core.PathExpander.Expand(rule.SourceFolder)).ToList();

    /// <summary>
    /// Moves on a worker thread: large files on their way to another drive take a while, and the UI thread also
    /// serves the global mouse hook, so blocking it would make the mouse stutter everywhere.
    /// </summary>
    private async Task<(int Ok, int Failed)> ExecuteMovesAsync(IReadOnlyList<RuleMatch> moves)
    {
        await _moveLock.WaitAsync();
        int ok;
        try { ok = await Task.Run(() => moves.Count(m => m.Destination is not null && FileOps.MoveExact(m.Item.Path, m.Destination))); }
        finally { _moveLock.Release(); }
        var failed = moves.Count - ok;
        _desktopItems?.Reload();
        foreach (var s in _folderSources.Values) s.Reload();
        RefreshItems();
        return (ok, failed);
    }

    private void ShowRules()
    {
        var window = new RulePreviewWindow(ComputeRules, ExecuteMovesAsync, OpenConfigInEditor);
        window.Show();
        window.Activate();
    }

    private void ScheduleCleanup()
    {
        _cleanupTimer.Stop();
        _cleanupTimer.Interval = TimeSpan.FromMinutes(Math.Max(5, _config.Settings.CleanupIntervalMinutes));
        _cleanupTimer.Start();
    }

    private async void RunAutoCleanup()
    {
        if (_moveLock.CurrentCount == 0) return; // still busy with the previous moves; next time then
        var now = DateTime.UtcNow;
        var moves = _config.Rules
            .Where(r => r.Enabled && r.AutoApply && r.Action == RuleAction.MoveToFolder)
            .SelectMany(r => RuleEngine.PreviewMoves(r, SourceItems(r), now))
            .ToList();
        if (moves.Count == 0) return;
        var (ok, failed) = await ExecuteMovesAsync(moves);
        _tray?.Notify(L.T("Paddock hat aufgeräumt", "Paddock has tidied up"), failed == 0
            ? L.T($"{ok} Element(e) verschoben.", $"{ok} item(s) moved.")
            : L.T($"{ok} verschoben, {failed} fehlgeschlagen.", $"{ok} moved, {failed} failed."));
    }

    // --- config persistence ----------------------------------------------------------------------------

    private void SaveSoon() => Restart(_saveTimer);

    /// <summary>config.json was written by a newer Paddock: this one has to end.</summary>
    public event Action<NewerConfigException>? NewerConfigFound;

    private void StopForNewerConfig(NewerConfigException ex)
    {
        _maySave = false;
        _saveTimer.Stop();
        NewerConfigFound?.Invoke(ex);
    }

    private void SaveNow()
    {
        _saveTimer.Stop();
        if (!_maySave) return;
        try { _store.Save(_config); }
        catch (NewerConfigException ex) { StopForNewerConfig(ex); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Error(L.T("Konfiguration konnte nicht gespeichert werden", "Could not save the configuration"), ex);
        }
    }

    private void WatchConfigFile()
    {
        _configWatcher = new FileSystemWatcher(Path.GetDirectoryName(_store.ConfigPath)!, "config.json")
        {
            NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName | NotifyFilters.Size,
        };
        FileSystemEventHandler handler = (_, _) => _dispatcher.BeginInvoke(() => Restart(_configReloadTimer));
        _configWatcher.Changed += handler;
        _configWatcher.Created += handler;
        _configWatcher.Renamed += (_, _) => _dispatcher.BeginInvoke(() => Restart(_configReloadTimer));
        _configWatcher.EnableRaisingEvents = true;
    }

    /// <summary>Picks up hand edits of config.json (e.g. new rules) without restarting.</summary>
    private void ReloadConfigFromDisk()
    {
        if (!_maySave) return; // about to end
        string text;
        try { text = File.ReadAllText(_store.ConfigPath); }
        catch (IOException) { Restart(_configReloadTimer); return; } // editor still writing

        if (text == _store.LastWrittenJson) return; // our own save
        try
        {
            var config = ConfigStore.Parse(text);
            _saveTimer.Stop();
            _config = config;
            _store.Save(_config, backupPrevious: false); // normalises and records it as known
            ApplyAllSettings();
            Log.Info(L.T("Konfiguration von Hand geändert und neu geladen.", "Configuration was edited by hand and reloaded."));
            _tray?.Notify("Paddock", L.T("Konfiguration neu geladen.", "Configuration reloaded."));
        }
        catch (NewerConfigException ex) { StopForNewerConfig(ex); }
        catch (Exception ex) when (ex is System.Text.Json.JsonException or InvalidDataException or NotSupportedException)
        {
            Log.Warn(L.T($"config.json ungültig: {ex.Message}", $"config.json is invalid: {ex.Message}"));
            _tray?.Notify(L.T("Paddock: config.json ungültig", "Paddock: config.json is invalid"), ex.Message, System.Windows.Forms.ToolTipIcon.Error);
        }
    }

    private bool IsRenderTest => _options.RenderTestDirectory is not null;

    /// <summary>For texts created from now on: menus and dialogs are built when opened, paddocks by BuildWindows.</summary>
    private void ApplyLanguage() => UiLanguages.Apply(_options.Language ?? _config.Settings.Language);

    private void ApplyAllSettings()
    {
        ApplyLanguage();
        ApplyIconHiding();
        ApplyWindowOrderLog();
        _theme = ResolveTheme();
        BuildWindows();
        if (IsRenderTest) return; // no global hotkeys/tray/cleanup next to a real instance
        ApplyGestureSettings();
        RenewSearchWindow();
        RegisterHotkeys();
        ScheduleCleanup();
        ScheduleUpdateCheck();
        BuildTray();
    }

    // Never in a render test: it may run next to a normal instance, whose hidden icons it would bring back on exit.
    private void ApplyIconHiding() => _desktop.SetIconsHidden(_config.Settings.HideDesktopIcons && !_options.KeepExplorerIcons && !IsRenderTest);

    private void ApplyGestureSettings()
    {
        if (_gestures is null) return;
        _gestures.DoubleClickEnabled = _config.Settings.QuickHideOnDoubleClick;
        _gestures.RightDragEnabled = _config.Settings.RightDragCreatesPaddock;
    }

    private void OpenConfigInEditor()
    {
        SaveNow();
        Process.Start(new ProcessStartInfo("notepad.exe", $"\"{_store.ConfigPath}\"") { UseShellExecute = true });
    }

    private void CreateSnapshot()
    {
        SaveNow();
        var name = InputDialog.Ask(L.T("Snapshot erstellen", "Create snapshot"), L.T("Bezeichnung:", "Label:"), DateTime.Now.ToString("g"));
        if (name is null) return;
        var path = _store.CreateSnapshot(_config, name);
        _tray?.Notify("Paddock", L.T($"Snapshot gespeichert:\n{Path.GetFileName(path)}", $"Snapshot saved:\n{Path.GetFileName(path)}"));
    }

    private void RestoreBackup()
    {
        using var dialog = new System.Windows.Forms.OpenFileDialog
        {
            Title = L.T("Backup oder Snapshot wiederherstellen", "Restore backup or snapshot"),
            InitialDirectory = _store.BackupDirectory,
            Filter = L.T("Paddock-Konfiguration (*.json)|*.json", "Paddock configuration (*.json)|*.json"),
        };
        if (dialog.ShowDialog() == System.Windows.Forms.DialogResult.OK) RestoreBackup(dialog.FileName);
    }

    /// <summary>
    /// Up to 0.8.0, an older Paddock mistook the config.json of a newer one for damaged, set it aside and went on with an older
    /// backup. Nothing is restored without asking. Either way the file ends up among the snapshots and is offered only once.
    /// </summary>
    private void OfferIntactBroken()
    {
        try
        {
            if (_store.ListIntactBroken() is not { Count: > 0 } found) return;
            var paddocks = ConfigStore.Parse(File.ReadAllText(found[0].Path)).Paddocks.Count;
            var restore = MessageBox.Show(L.T(
                    $"Eine ältere Paddock-Version hat Einstellungen als beschädigt beiseitegelegt, obwohl sie in Ordnung sind:\n\nStand vom {found[0].Timestamp:g} mit {paddocks} Paddocks (jetzt: {_config.Paddocks.Count}).\n\nDiesen Stand wiederherstellen? Der jetzige wird vorher gesichert. Mit \"Nein\" bleibt alles, wie es ist; der Stand liegt dann unter Sicherung → Backup wiederherstellen.",
                    $"An older version of Paddock set settings aside as damaged although they are fine:\n\nSaved on {found[0].Timestamp:g} with {paddocks} paddocks (now: {_config.Paddocks.Count}).\n\nRestore them? The current settings are backed up first. With \"No\" everything stays as it is; you will find them under Backup → Restore backup."),
                "Paddock", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes;
            var snapshots = found.Select(_store.KeepAsSnapshot).ToList();
            Log.Info(L.T($"{snapshots.Count} zu Unrecht als beschädigt beiseitegelegte Konfiguration(en) als Snapshot aufgehoben, wiederhergestellt: {(restore ? "ja" : "nein")}.",
                $"Kept {snapshots.Count} configuration(s) wrongly set aside as damaged as snapshots, restored: {(restore ? "yes" : "no")}."));
            if (restore) RestoreBackup(snapshots[0]);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Warn(L.T($"Beiseitegelegte Konfiguration nicht nutzbar: {ex.Message}", $"Cannot use the configuration set aside: {ex.Message}"));
        }
    }

    private void RestoreBackup(string path)
    {
        try
        {
            var restored = ConfigStore.Parse(File.ReadAllText(path));
            SaveNow(); // changes of the last second belong into the backup, too
            if (!_maySave) return;
            _config = restored;
            _store.Save(_config); // current state goes into the backups first
            ApplyAllSettings();
            _tray?.Notify("Paddock", L.T("Backup wiederhergestellt.", "Backup restored."));
        }
        catch (Exception ex) when (ex is System.Text.Json.JsonException or InvalidDataException or NotSupportedException or NewerConfigException or IOException)
        {
            MessageBox.Show(L.T($"Backup konnte nicht geladen werden:\n{ex.Message}", $"The backup could not be loaded:\n{ex.Message}"), "Paddock", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    // --- tray ------------------------------------------------------------------------------------------

    private void BuildTray()
    {
        _tray ??= new TrayIcon(() => _search?.Toggle());
        var s = _config.Settings;
        _tray.Menu.Items.Clear();
        if (_availableUpdate is { } update)
        {
            _tray.Add(L.T($"Update verfügbar: Paddock {update.Version.ToString(3)} …", $"Update available: Paddock {update.Version.ToString(3)} …"), OpenUpdatePage).Font =
                new System.Drawing.Font(_tray.Menu.Font, System.Drawing.FontStyle.Bold);
            _tray.Separator();
        }
        _tray.Add(L.T("Suchen", "Search"), () => _search?.Toggle(), shortcut: s.SearchHotkey);
        _tray.Add(L.T("Paddocks aus-/einblenden", "Hide/show paddocks"), ToggleQuickHide, shortcut: s.QuickHideHotkey);
        _tray.Separator();
        _tray.Add(L.T("Neues Paddock", "New paddock"), () => CreatePaddock(PaddockKind.Items, null));
        _tray.Add(L.T("Neues Ordner-Paddock …", "New folder paddock …"), () => CreatePaddock(PaddockKind.Folder, null));
        var widgets = _tray.Submenu(L.T("Neues Widget", "New widget"));
        foreach (var plugin in _plugins.All.OrderBy(p => p.DisplayName, StringComparer.CurrentCultureIgnoreCase))
            _tray.AddTo(widgets, plugin.DisplayName, () => CreatePluginPaddock(plugin.Id, null)).ToolTipText = plugin.Description;
        widgets.DropDownItems.Add(new System.Windows.Forms.ToolStripSeparator());
        _tray.AddTo(widgets, L.T("Weitere Widgets …", "More widgets …"), () => ShowSettings(plugins: true));
        _tray.Separator();
        BuildProfileMenu();
        _tray.Add(L.T("Regeln && Aufräumen …", "Rules && cleanup …"), ShowRules);
        var backup = _tray.Submenu(L.T("Sicherung", "Backup"));
        _tray.AddTo(backup, L.T("Snapshot erstellen …", "Create snapshot …"), CreateSnapshot);
        _tray.AddTo(backup, L.T("Backup wiederherstellen …", "Restore backup …"), RestoreBackup);
        backup.DropDownItems.Add(new System.Windows.Forms.ToolStripSeparator());
        _tray.AddTo(backup, L.T("Aus anderem Organizer importieren …", "Import from another organizer …"), ImportFromOrganizer);
        _tray.Add(L.T("Einstellungen …", "Settings …"), ShowSettings);
        _tray.Separator();
        _tray.Add(L.T("Beenden", "Exit"), () => System.Windows.Application.Current.Shutdown());
        _tray.ApplyTheme();
    }
}
