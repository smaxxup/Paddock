using Paddock.Core.Layout;
using Paddock.Core.Model;

namespace Paddock.App.Paddocks;

/// <summary>What a paddock window needs from the application; keeps the window free of global state.</summary>
public interface IPaddockHost
{
    AppSettings Settings { get; }

    /// <summary>Global icon size in DIP (explicit setting or Explorer's desktop icon size).</summary>
    int IconSizeDip { get; }

    /// <summary>Icon size of one paddock: its own override or the global size.</summary>
    int IconSizeFor(PaddockViewModel paddock);

    /// <summary>Per-paddock override; null = use the global size.</summary>
    void SetPaddockIconSize(PaddockViewModel paddock, int? size);

    /// <summary>Ctrl+wheel: one step larger (+1) or smaller (-1) for this paddock.</summary>
    void StepIconSize(PaddockViewModel paddock, int direction);
    IReadOnlyList<MonitorInfo> Monitors { get; }

    /// <summary>Window that paddocks are parented to in <see cref="AttachMode.Desktop"/>; zero means fallback mode.</summary>
    IntPtr DesktopHostWindow { get; }

    /// <summary>
    /// Keeps the rectangle inside its monitor's work area and optionally snaps it to the grid/other paddocks.
    /// Moving keeps the size; resizing keeps the top-left corner.
    /// </summary>
    PixelRect ConstrainRect(string paddockId, PixelRect rect, bool resizing, bool snap);

    /// <summary>The rectangle with the wanted height, limited by the paddock below and the monitor's work area.</summary>
    PixelRect FitHeight(string paddockId, PixelRect rect, int height);
    void PlacementChanged(PaddockViewModel paddock, PixelRect rect);
    void ConfigChanged(PaddockViewModel paddock, bool reassignItems);

    void OpenItem(PaddockViewModel paddock, ItemViewModel item, bool reveal);
    void DropPaths(PaddockViewModel target, IReadOnlyList<string> paths, string? beforePath, bool copy);
    void RemoveFromPaddock(PaddockViewModel paddock, IReadOnlyList<string> paths);

    /// <summary>A paddock started a selection; others clear theirs (one selection, like on the desktop).</summary>
    void SelectionStarted(PaddockViewModel paddock);

    void DeleteItems(IReadOnlyList<string> paths, bool permanently);
    void RenameItem(PaddockViewModel paddock, ItemViewModel item);

    void ChooseFolder(PaddockViewModel paddock);
    void EditPlugin(PaddockViewModel paddock);
    void ShowSettings(bool plugins);

    /// <summary>Choose the file types that go into this paddock when they land on the desktop.</summary>
    void EditFileTypes(PaddockViewModel paddock);

    /// <summary>Colour dialog for one paddock (background, title bar, text) with live preview.</summary>
    void EditPaddockColors(PaddockViewModel paddock);

    /// <summary>A paddock's own colours changed (preset chosen): refresh and save.</summary>
    void PaddockColorsChanged(PaddockViewModel paddock);

    /// <summary>Installed widget plugins (built-in and DLLs) as (id, display name).</summary>
    IReadOnlyList<(string Id, string Name)> AvailablePlugins { get; }

    void CreatePluginPaddock(string pluginId, PixelRect? near);
    void CreatePaddock(PaddockKind kind, PixelRect? near);
    void DeletePaddock(PaddockViewModel paddock);
}
