using System.Runtime.InteropServices;
using System.Windows.Threading;
using Paddock.App.Desktop;
using Paddock.App.Dialogs;
using Paddock.App.Infrastructure;
using Paddock.Core.Model;
using Paddock.Core.Profiles;

namespace Paddock.App;

/// <summary>Profiles (which paddocks are visible) and gaming mode (fullscreen detection).</summary>
internal sealed partial class AppController
{
    private DispatcherTimer? _profileTimer, _gamingTimer;
    private bool _gaming;
    private string? _effectiveProfile;

    [DllImport("shell32.dll")]
    private static extern int SHQueryUserNotificationState(out int state);
    private const int QUNS_BUSY = 2, QUNS_RUNNING_D3D_FULL_SCREEN = 3, QUNS_PRESENTATION_MODE = 4;

    private void StartProfileAndGamingWatch()
    {
        // Schedules change at most per minute; a cheap shell query every 3 s detects fullscreen games.
        _profileTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(30) };
        _profileTimer.Tick += (_, _) => ApplyVisibility();
        _profileTimer.Start();
        _gamingTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
        _gamingTimer.Tick += (_, _) => CheckGaming();
        _gamingTimer.Start();
    }

    private void StopProfileAndGamingWatch()
    {
        _profileTimer?.Stop();
        _gamingTimer?.Stop();
    }

    private void CheckGaming()
    {
        var gm = _config.Settings.GamingMode;
        var now = gm.Enabled && SHQueryUserNotificationState(out var state) == 0
                  && state is QUNS_BUSY or QUNS_RUNNING_D3D_FULL_SCREEN or QUNS_PRESENTATION_MODE;
        if (now == _gaming) return;
        _gaming = now;
        Log.Info(now ? L.T("Vollbild-Anwendung erkannt: Gaming-Modus an.", "Full-screen application detected: gaming mode on.") : L.T("Gaming-Modus aus.", "Gaming mode off."));
        ApplyVisibility();
    }

    /// <summary>Shows/hides every paddock according to hide/show, gaming mode and the effective profile.</summary>
    private void ApplyVisibility()
    {
        var gm = _config.Settings.GamingMode;
        var profile = ProfileSelector.Effective(_config, DateTime.Now, _gaming);
        if (profile?.Name != _effectiveProfile)
        {
            _effectiveProfile = profile?.Name;
            Log.Info(L.T($"Profil: {_effectiveProfile ?? "alle Paddocks"}", $"Profile: {_effectiveProfile ?? "all paddocks"}"));
        }
        var hideForGame = _gaming && gm.HidePaddocks && profile?.WhenGaming != true;
        var pauseAll = _gaming && gm.PauseWidgets;

        int shown = 0, hidden = 0;
        foreach (var (id, w) in _windows)
        {
            var visible = !_quickHidden && !hideForGame && ProfileSelector.IsVisible(profile, id);
            if (visible && !w.IsVisible) { w.Show(); w.PlaceAt(w.Rect); shown++; }
            else if (!visible && w.IsVisible) { w.Hide(); hidden++; }
            try { w.ViewModel.Widget?.SetPaused(!visible || pauseAll); }
            catch (Exception ex) { Log.Error($"Plugin {w.ViewModel.Config.PluginId}: SetPaused", ex); }
        }
        if (shown + hidden > 0) WindowOrderLog.Note($"visibility: {shown} shown, {hidden} hidden, gaming={_gaming}, quickHidden={_quickHidden}");
        _widgetsPaused = pauseAll;
    }

    private void SelectProfile(string? name)
    {
        _config.ActiveProfile = name;
        _quickHidden = false;
        ApplyVisibility();
        SaveSoon();
        if (!IsRenderTest) BuildTray();
    }

    /// <summary>A new paddock should be visible right away, so it joins the profile currently in effect.</summary>
    private void AddToActiveProfile(string paddockId)
    {
        if (_effectiveProfile is { } name && ProfileSelector.Find(_config, name) is { Paddocks.Count: > 0 } profile)
            profile.Paddocks.Add(paddockId);
    }

    private void SaveCurrentViewAsProfile()
    {
        var name = InputDialog.Ask(L.T("Profil speichern", "Save profile"), L.T("Name des Profils (z. B. Arbeit, Gaming, Abend):", "Name of the profile (e.g. Work, Gaming, Evening):"), "");
        if (string.IsNullOrWhiteSpace(name)) return;
        name = name.Trim();
        var visible = _windows.Where(kv => kv.Value.IsVisible).Select(kv => kv.Key).ToList();
        if (ProfileSelector.Find(_config, name) is { } existing) existing.Paddocks = visible;
        else _config.Profiles.Add(new ProfileConfig { Name = name, Paddocks = visible });
        SelectProfile(name);
        _tray?.Notify("Paddock", L.T(
            $"Profil \"{name}\" mit {visible.Count} Paddock(s) gespeichert. " +
            "Hotkey, Zeitplan und Gaming-Automatik lassen sich in der config.json festlegen.",
            $"Profile \"{name}\" with {visible.Count} paddock(s) saved. " +
            "Hotkey, schedule and automatic gaming mode can be set in config.json."));
    }

    private void BuildProfileMenu()
    {
        if (_tray is null) return;
        var effective = _effectiveProfile ?? (_config.ActiveProfile is null ? null : ProfileSelector.Find(_config, _config.ActiveProfile)?.Name);
        var menu = _tray.Submenu(effective is null ? L.T("Profil", "Profile") : L.T($"Profil: {effective}", $"Profile: {effective}"));
        _tray.AddTo(menu, L.T("Alle Paddocks", "All paddocks"), () => SelectProfile(null), _config.ActiveProfile is null);
        foreach (var p in _config.Profiles)
        {
            var label = p.Name + (p.WhenGaming ? L.T(" (beim Spielen)", " (while gaming)") : "") + (p.Schedule is not null ? L.T(" (Zeitplan)", " (schedule)") : "");
            var item = _tray.AddTo(menu, label, () => SelectProfile(p.Name),
                string.Equals(_config.ActiveProfile, p.Name, StringComparison.OrdinalIgnoreCase));
            if (p.Hotkey is { Length: > 0 } hk) { item.ShortcutKeyDisplayString = hk; item.ShowShortcutKeys = true; }
        }
        menu.DropDownItems.Add(new System.Windows.Forms.ToolStripSeparator());
        _tray.AddTo(menu, L.T("Aktuelle Ansicht als Profil speichern …", "Save current view as profile …"), SaveCurrentViewAsProfile);
        if (_config.Profiles.Count > 0)
        {
            var delete = new System.Windows.Forms.ToolStripMenuItem(L.T("Profil löschen", "Delete profile"));
            foreach (var p in _config.Profiles.ToList())
            {
                var item = new System.Windows.Forms.ToolStripMenuItem(p.Name);
                item.Click += (_, _) =>
                {
                    _config.Profiles.Remove(p);
                    if (string.Equals(_config.ActiveProfile, p.Name, StringComparison.OrdinalIgnoreCase)) _config.ActiveProfile = null;
                    ApplyVisibility();
                    RegisterHotkeys();
                    SaveSoon();
                    BuildTray();
                };
                delete.DropDownItems.Add(item);
            }
            menu.DropDownItems.Add(delete);
        }
        var gm = _config.Settings.GamingMode;
        menu.DropDownItems.Add(new System.Windows.Forms.ToolStripSeparator());
        _tray.AddTo(menu, L.T("Gaming-Modus: bei Vollbild ausblenden", "Gaming mode: hide in full screen"), () =>
        {
            gm.Enabled = !gm.Enabled;
            CheckGaming();
            ApplyVisibility();
            SaveSoon();
            BuildTray();
        }, gm.Enabled);
    }
}
