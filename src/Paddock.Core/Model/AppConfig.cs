using System.Text.Json.Nodes;

namespace Paddock.Core.Model;

/// <summary>Root of the persisted configuration (config.json).</summary>
public sealed class AppConfig
{
    /// <summary>2: widgets became plugins (kind "plugin" + pluginId/pluginSettings), profiles.</summary>
    /// <summary>3: the paddocks and everything that refers to them got their present names.</summary>
    public const int CurrentSchemaVersion = 3;

    public int SchemaVersion { get; set; } = CurrentSchemaVersion;
    public AppSettings Settings { get; set; } = new();
    public List<PaddockConfig> Paddocks { get; set; } = [];
    public List<RuleConfig> Rules { get; set; } = [];

    /// <summary>Paddock placements per monitor setup, keyed by <see cref="Layout.MonitorSignature"/>.</summary>
    public Dictionary<string, LayoutProfile> LayoutProfiles { get; set; } = [];

    /// <summary>Named sets of visible paddocks (e.g. Arbeit / Gaming / Abend).</summary>
    public List<ProfileConfig> Profiles { get; set; } = [];

    /// <summary>Name of the profile chosen by hand; null = all paddocks visible (or a scheduled profile).</summary>
    public string? ActiveProfile { get; set; }
}

public sealed class ProfileConfig
{
    public string Name { get; set; } = L.T("Profil", "Profile");

    /// <summary>Visible paddocks; empty = all.</summary>
    public List<string> Paddocks { get; set; } = [];

    public string? Hotkey { get; set; }

    /// <summary>Activated automatically while a fullscreen game runs.</summary>
    public bool WhenGaming { get; set; }

    /// <summary>Optional automatic time window, e.g. days "Mo-Fr", from "08:00", to "17:00".</summary>
    public ProfileSchedule? Schedule { get; set; }
}

public sealed class ProfileSchedule
{
    /// <summary>Comma separated weekdays or ranges in German or English short form: "Mo-Fr", "Sa,So", "Mon-Fri".</summary>
    public string Days { get; set; } = "Mo-Fr";
    public string From { get; set; } = "08:00";
    public string To { get; set; } = "17:00";
}

public sealed class GamingModeConfig
{
    /// <summary>Detect fullscreen games/presentations.</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>Hide paddocks while gaming (unless a profile with whenGaming exists).</summary>
    public bool HidePaddocks { get; set; } = true;

    /// <summary>Pause widget polling while gaming.</summary>
    public bool PauseWidgets { get; set; } = true;
}

public sealed class AppSettings
{
    public UiLanguage Language { get; set; } = UiLanguage.Auto;

    /// <summary>Hide Explorer's own desktop icon list while Paddock runs (restored on exit).</summary>
    public bool HideDesktopIcons { get; set; } = true;
    public AttachMode AttachMode { get; set; } = AttachMode.Desktop;
    public bool QuickHideOnDoubleClick { get; set; } = true;
    public bool RightDragCreatesPaddock { get; set; } = true;
    public string SearchHotkey { get; set; } = "Ctrl+Alt+F";
    public string QuickHideHotkey { get; set; } = "Ctrl+Alt+H";
    /// <summary>Icon size in DIP; 0 = same as Explorer's desktop icon size.</summary>
    public int IconSize { get; set; }
    public int SnapGrid { get; set; } = 8;
    /// <summary>Distance in DIP paddocks keep from the screen edges while snapping is active (Alt ignores it).</summary>
    public int ScreenMargin { get; set; }
    /// <summary>Distance in DIP that paddocks snap to next to each other; 0 = edge to edge.</summary>
    public int PaddockSpacing { get; set; }
    public bool RollupOnHover { get; set; } = true;
    public int BackupCount { get; set; } = 20;
    public int CleanupIntervalMinutes { get; set; } = 30;

    /// <summary>Diagnosis for paddocks in front of open windows: logs changes of the window order (window classes, no titles).</summary>
    public bool LogWindowOrder { get; set; }

    /// <summary>Once a day, ask GitHub whether a newer release exists (off by default: Paddock makes no requests of its own otherwise).</summary>
    public bool CheckForUpdates { get; set; }

    /// <summary>
    /// Plugins the user switched on or off, by id. Not listed: installed ones are on, bundled ones are on while a paddock
    /// uses them (see PluginCatalog.IsActive).
    /// </summary>
    public Dictionary<string, bool> Plugins { get; set; } = [];
    public ThemeConfig Theme { get; set; } = new();
    public GamingModeConfig GamingMode { get; set; } = new();
}

public enum AttachMode
{
    /// <summary>Paddock windows are owned by the window that hosts the desktop view: above the wallpaper, below apps, survive Win+D.</summary>
    Desktop,
    /// <summary>Top-level windows pinned to the bottom of the z-order (fallback).</summary>
    BottomMost,
}

public sealed class ThemeConfig
{
    // Dark palette (used always, or when Windows is in dark mode with FollowSystemMode).
    public string Background { get; set; } = "#B0202020";
    public string TitleBackground { get; set; } = "#D0181818";
    public string Foreground { get; set; } = "#FFF2F2F2";

    // Light palette (used when FollowSystemMode is on and Windows apps are in light mode).
    public string LightBackground { get; set; } = "#B8F3F3F3";
    public string LightTitleBackground { get; set; } = "#D8E4E4E4";
    public string LightForeground { get; set; } = "#FF1B1B1B";

    public string Accent { get; set; } = "#FF4CC2FF";

    /// <summary>Use the Windows accent colour instead of <see cref="Accent"/>.</summary>
    public bool UseWindowsAccent { get; set; }

    /// <summary>Switch between the dark and light palette with Windows' app mode.</summary>
    public bool FollowSystemMode { get; set; } = true;

    public double CornerRadius { get; set; } = 8;
}

public enum PaddockKind
{
    /// <summary>Shows desktop items assigned to it (manually or by rules).</summary>
    Items,
    /// <summary>Live view of an arbitrary folder.</summary>
    Folder,
    /// <summary>Schema 1 homelab widget; migrated to <see cref="Plugin"/> with id "homelab" on load.</summary>
    Widget,
    /// <summary>Content provided by a widget plugin (built-in or DLL).</summary>
    Plugin,
}

public enum SortMode { Manual, Name, Type, Modified }

public enum PaddockView
{
    Icons,
    /// <summary>One row per entry with a small icon, date and size (folder paddocks only).</summary>
    List,
}

public sealed class PaddockConfig
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Title { get; set; } = L.T("Neues Paddock", "New paddock");
    public PaddockKind Kind { get; set; } = PaddockKind.Items;

    /// <summary>Receives every desktop item no other paddock claims. At most one paddock should set this.</summary>
    public bool IsCatchAll { get; set; }

    /// <summary>Explicitly assigned desktop item paths, in manual order.</summary>
    public List<string> Items { get; set; } = [];

    public string? FolderPath { get; set; }
    public SortMode Sort { get; set; } = SortMode.Manual;
    public PaddockView View { get; set; } = PaddockView.Icons;
    public bool Collapsed { get; set; }

    /// <summary>The height follows the content (paddocks with items only); the width stays as chosen.</summary>
    public bool AutoHeight { get; set; }

    /// <summary>Icon size override in DIP for this paddock; null = global setting.</summary>
    public int? IconSize { get; set; }

    /// <summary>Optional per-paddock background override (#AARRGGBB).</summary>
    public string? Color { get; set; }

    /// <summary>Optional per-paddock title bar colour (#AARRGGBB).</summary>
    public string? TitleColor { get; set; }

    /// <summary>Optional per-paddock text colour (#AARRGGBB).</summary>
    public string? TextColor { get; set; }

    /// <summary>Schema 1 only (homelab widget); moved into <see cref="PluginSettings"/> by the migration.</summary>
    public JsonObject? Widget { get; set; }

    /// <summary>For <see cref="PaddockKind.Plugin"/>: the plugin's id, e.g. "homelab".</summary>
    public string? PluginId { get; set; }

    /// <summary>For <see cref="PaddockKind.Plugin"/>: the plugin's own settings.</summary>
    public JsonObject? PluginSettings { get; set; }

    /// <summary>Used when no layout profile knows this paddock yet.</summary>
    public PaddockPlacement? DefaultPlacement { get; set; }
}

/// <summary>Paddock rectangle relative to a monitor's work area (all values are fractions 0..1).</summary>
public sealed record PaddockPlacement(string Monitor, double X, double Y, double Width, double Height);

public sealed class LayoutProfile
{
    public string Name { get; set; } = "";
    public DateTime LastUsedUtc { get; set; } = DateTime.UtcNow;
    public Dictionary<string, PaddockPlacement> Placements { get; set; } = [];
}

public enum RuleAction
{
    /// <summary>Show the item in a paddock. Purely visual, never touches the file.</summary>
    AssignToPaddock,
    /// <summary>Move the file into a folder. Only runs after preview confirmation unless AutoApply is set.</summary>
    MoveToFolder,
}

public enum MatchMode { All, Any }

public sealed class RuleConfig
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = L.T("Neue Regel", "New rule");
    public bool Enabled { get; set; } = true;
    public MatchMode Match { get; set; } = MatchMode.All;
    public List<RuleCondition> Conditions { get; set; } = [];
    public RuleAction Action { get; set; } = RuleAction.AssignToPaddock;
    public string? TargetPaddockId { get; set; }

    /// <summary>Destination for MoveToFolder; supports environment variables and {yyyy}/{MM}/{dd}.</summary>
    public string? TargetFolder { get; set; }

    /// <summary>Folder scanned by MoveToFolder rules; null means the desktop.</summary>
    public string? SourceFolder { get; set; }

    /// <summary>For MoveToFolder: run periodically without asking. AssignToPaddock rules always apply live.</summary>
    public bool AutoApply { get; set; }
}

public enum ConditionField { Name, Extension, Kind, AgeDays, SizeMB }

public enum ConditionOp { Contains, StartsWith, EndsWith, Equals, Regex, In, GreaterThan, LessThan }

public sealed record RuleCondition(ConditionField Field, ConditionOp Op, string Value);
