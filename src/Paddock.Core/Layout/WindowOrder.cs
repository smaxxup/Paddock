namespace Paddock.Core.Layout;

/// <summary>One top-level window, as far as the window order log is concerned. No titles: they contain file names.</summary>
/// <param name="Ordinary">A visible application window: not minimized, always on top, a tool window or part of the shell.</param>
public sealed record OrderedWindow(string ClassName, bool IsPaddock, bool Ordinary, PixelRect Rect);

public enum LowerWindow { Application, Desktop, Other }

/// <summary>Where paddocks belong in the window order, and texts for its log (settings.logWindowOrder).</summary>
public static class WindowOrder
{
    /// <summary>
    /// Windows moves all windows with the same owner together. Paddocks are owned by the desktop, so any dialog of the desktop
    /// or of a paddock that comes to the front would take them along, and they would stay in front of every other window.
    /// A paddock that already lies directly above the desktop has no reason to follow, except if the desktop itself is in front
    /// (Win+D, click on the desktop).
    /// </summary>
    /// <param name="below">The windows below the paddock, from top to bottom.</param>
    public static bool StaysInPlace(bool desktopInFront, IEnumerable<LowerWindow> below) =>
        !desktopInFront && below.FirstOrDefault(w => w != LowerWindow.Other, LowerWindow.Application) == LowerWindow.Desktop;

    private static readonly (uint Flag, string Name)[] FlagNames =
    [
        (0x1, "NOSIZE"), (0x2, "NOMOVE"), (0x4, "NOZORDER"), (0x8, "NOREDRAW"), (0x10, "NOACTIVATE"), (0x20, "FRAMECHANGED"),
        (0x40, "SHOWWINDOW"), (0x80, "HIDEWINDOW"), (0x100, "NOCOPYBITS"), (0x200, "NOOWNERZORDER"), (0x400, "NOSENDCHANGING"),
        (0x2000, "DEFERERASE"), (0x4000, "ASYNCWINDOWPOS"),
    ];

    /// <summary>SWP_* flags by name; unknown bits as hex number.</summary>
    public static string Flags(uint flags)
    {
        var names = FlagNames.Where(f => (flags & f.Flag) != 0).Select(f => f.Name).ToList();
        var rest = flags & ~FlagNames.Aggregate(0u, (all, f) => all | f.Flag);
        if (rest != 0) names.Add($"0x{rest:X}");
        return names.Count == 0 ? "0" : string.Join("|", names);
    }

    /// <summary>WPF and others put the program's file name into the class: "HwndWrapper[Editor.exe;;guid]" → "HwndWrapper".</summary>
    public static string ShortClass(string className) => className.Split('[', ':')[0];

    /// <summary>Application windows that a paddock lies in front of, although it should be behind them.</summary>
    /// <param name="topToBottom">All top-level windows.</param>
    public static IReadOnlyList<string> CoveredByPaddocks(IEnumerable<OrderedWindow> topToBottom)
    {
        var paddocks = new List<PixelRect>();
        var covered = new List<string>();
        foreach (var w in topToBottom)
        {
            if (w.IsPaddock) paddocks.Add(w.Rect);
            else if (w.Ordinary && paddocks.Any(p => Overlap(p, w.Rect))) covered.Add(ShortClass(w.ClassName));
        }
        return covered;
    }

    private static bool Overlap(PixelRect a, PixelRect b) =>
        a.X < b.Right && b.X < a.Right && a.Y < b.Bottom && b.Y < a.Bottom;
}

/// <summary>Dragging a paddock repeats the same reorder all the time; each one is wanted once between two state lines.</summary>
public sealed class RepeatFilter
{
    private readonly HashSet<string> _seen = [];
    private int _skipped;

    public bool IsNew(string line)
    {
        if (_seen.Add(line)) return true;
        _skipped++;
        return false;
    }

    /// <summary>Starts over and returns how many lines were left out.</summary>
    public int Reset()
    {
        _seen.Clear();
        var skipped = _skipped;
        _skipped = 0;
        return skipped;
    }
}
