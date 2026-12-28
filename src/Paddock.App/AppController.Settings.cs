using System.Diagnostics;
using System.Windows.Threading;
using Paddock.App.Desktop;
using Paddock.App.Dialogs;
using Paddock.App.Infrastructure;
using Paddock.Core.Config;
using Paddock.Core.Layout;
using Paddock.Core.Model;
using Paddock.Core.Updates;

namespace Paddock.App;

/// <summary>Settings window and the optional update check.</summary>
internal sealed partial class AppController
{
    private SettingsWindow? _settingsWindow;
    private DispatcherTimer? _updateTimer;
    private ReleaseInfo? _availableUpdate;
    private string? _notifiedUpdateTag;

    private void ShowSettings() => ShowSettings(plugins: false);

    /// <param name="plugins">Open the page "Plugins".</param>
    public void ShowSettings(bool plugins)
    {
        if (_settingsWindow is not null)
        {
            _settingsWindow.Activate();
            return;
        }
        var before = ConfigStore.FromSettings<AppSettings>(ConfigStore.ToSettings(_config.Settings));
        var edited = ConfigStore.FromSettings<AppSettings>(ConfigStore.ToSettings(_config.Settings));
        // Global hotkeys would swallow the combination the user is trying to record.
        _messages?.UnregisterAllHotkeys();
        _settingsWindow = new SettingsWindow(edited, Autostart.IsEnabled, ExplorerSettings.DesktopIconSize(),
            () => CheckForUpdateAsync(manual: true), EditAppearance, OpenConfigInEditor, OpenDataFolder,
            new PluginPage(PluginRows, InstallPlugin, RemovePlugin), showPlugins: plugins);
        try
        {
            if (_settingsWindow.ShowDialog() == true) ApplySettingsChange(before, edited, _settingsWindow.Autostart);
        }
        finally
        {
            _settingsWindow = null;
            RegisterHotkeys();
        }
    }

    /// <summary>Applies only what changed, so widgets keep their connections and paddocks don't flicker.</summary>
    private void ApplySettingsChange(AppSettings before, AppSettings after, bool autostart)
    {
        after.Theme = _config.Settings.Theme; // edited live by the colour editor meanwhile
        _config.Settings = after;

        if (autostart != Autostart.IsEnabled) Autostart.Set(autostart);
        if (before.HideDesktopIcons != after.HideDesktopIcons) ApplyIconHiding();
        ApplyGestureSettings();
        ApplyWindowOrderLog();
        if (!before.Plugins.OrderBy(p => p.Key).SequenceEqual(after.Plugins.OrderBy(p => p.Key))) RefreshPlugins();
        if (before.Language != after.Language)
        {
            ApplyLanguage();
            RenewSearchWindow();
        }
        if (before.AttachMode != after.AttachMode || before.Language != after.Language) BuildWindows(); // different owner, new texts
        else if (before.IconSize != after.IconSize)
        {
            foreach (var w in _windows.Values) w.ApplySettings();
            RefreshItems();
        }
        if (before.ScreenMargin != after.ScreenMargin) MoveInsideScreenMargin();
        if (before.CleanupIntervalMinutes != after.CleanupIntervalMinutes) ScheduleCleanup();
        CheckGaming();
        ApplyVisibility();
        ScheduleUpdateCheck();
        SaveSoon();
        BuildTray();
    }

    /// <summary>A new margin should be visible right away, not only once each paddock is dragged.</summary>
    private void MoveInsideScreenMargin()
    {
        foreach (var window in _windows.Values.ToList())
        {
            var monitor = LayoutResolver.MonitorAt(window.Rect.CenterX, window.Rect.CenterY, _monitors);
            var inside = LayoutResolver.ClampInto(window.Rect, UsableArea(monitor), monitor.DpiScale);
            if (inside == window.Rect) continue;
            window.PlaceAt(inside);
            PlacementChanged(window.ViewModel, inside);
        }
    }

    private void OpenDataFolder() =>
        Process.Start(new ProcessStartInfo("explorer.exe", $"\"{Path.GetDirectoryName(_store.ConfigPath)}\"") { UseShellExecute = true });

    // --- updates -------------------------------------------------------------------------------------------

    /// <summary>First check two minutes after start (not to slow it down), then once a day.</summary>
    private void ScheduleUpdateCheck()
    {
        if (IsRenderTest) return;
        if (!_config.Settings.CheckForUpdates)
        {
            _updateTimer?.Stop();
            return;
        }
        if (_updateTimer is { IsEnabled: true }) return;
        _updateTimer ??= new DispatcherTimer();
        _updateTimer.Interval = TimeSpan.FromMinutes(2);
        _updateTimer.Tick -= OnUpdateTimer;
        _updateTimer.Tick += OnUpdateTimer;
        _updateTimer.Start();
    }

    private async void OnUpdateTimer(object? sender, EventArgs e)
    {
        _updateTimer!.Interval = TimeSpan.FromHours(24);
        await CheckForUpdateAsync(manual: false);
    }

    /// <returns>A sentence for the settings window.</returns>
    private async Task<string> CheckForUpdateAsync(bool manual)
    {
        var (release, error) = await UpdateChecker.CheckAsync();
        var current = UpdateChecker.CurrentVersion;
        if (release is null)
        {
            if (!manual) Log.Info(L.T($"Update-Prüfung: {error}", $"Update check: {error}"));
            return error ?? "";
        }
        if (!UpdateCheck.IsNewer(release, current))
        {
            _availableUpdate = null;
            return L.T($"Paddock ist aktuell (Version {current.ToString(3)}).", $"Paddock is up to date (version {current.ToString(3)}).");
        }
        _availableUpdate = release;
        Log.Info(L.T($"Neue Version verfügbar: {release.Tag}", $"New version available: {release.Tag}"));
        BuildTray();
        if (_notifiedUpdateTag != release.Tag)
        {
            _notifiedUpdateTag = release.Tag;
            if (!manual) _tray?.Notify(L.T("Paddock-Update verfügbar", "Paddock update available"), L.T($"Version {release.Version.ToString(3)} ist erschienen. Tray-Menü → „Update verfügbar“.",
                $"Version {release.Version.ToString(3)} has been released. Tray menu → “Update available”."));
        }
        return L.T($"Version {release.Version.ToString(3)} ist verfügbar (installiert: {current.ToString(3)}). Im Tray-Menü steht der Link zur Download-Seite.",
            $"Version {release.Version.ToString(3)} is available (installed: {current.ToString(3)}). The tray menu has the link to the download page.");
    }

    private void OpenUpdatePage()
    {
        if (_availableUpdate is { } release)
            Process.Start(new ProcessStartInfo(release.PageUrl) { UseShellExecute = true });
    }
}
