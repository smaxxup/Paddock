using Paddock.App.Interop;

namespace Paddock.App.Desktop;

/// <summary>
/// Locates the window that hosts Explorer's desktop view and manages the (non-persistent) hiding
/// of Explorer's own icon list. Nothing is injected into Explorer: we only call ShowWindow
/// on its windows, and Explorer restores everything by itself when it restarts.
/// </summary>
internal sealed class DesktopHost : IDisposable
{
    public IntPtr HostWindow { get; private set; }
    public IntPtr DefView { get; private set; }
    public IntPtr ListView { get; private set; }
    public bool IsAvailable => HostWindow != IntPtr.Zero && Native.IsWindow(HostWindow);

    /// <summary>Still connected to the living desktop view found by the last <see cref="Refresh"/>.</summary>
    public bool IsAttached => IsAvailable && Native.IsWindow(ListView) && Native.GetParent(DefView) == HostWindow;

    private bool _iconsHiddenByUs;
    private IntPtr _winEventHook;
    private Native.WinEventProc? _winEventProc; // keep delegate alive while hooked
    private bool _wantHidden;

    /// <summary>Finds Progman/WorkerW → SHELLDLL_DefView → SysListView32. Returns false if Explorer isn't ready.</summary>
    public bool Refresh()
    {
        HostWindow = DefView = ListView = IntPtr.Zero;

        var progman = Native.FindWindow("Progman", null);
        var defView = progman == IntPtr.Zero ? IntPtr.Zero : Native.FindWindowEx(progman, IntPtr.Zero, "SHELLDLL_DefView", null);
        if (defView == IntPtr.Zero)
        {
            // With an animated/slideshow wallpaper Explorer moves the view into a top-level WorkerW.
            Native.EnumWindows((hwnd, _) =>
            {
                if (Native.ClassName(hwnd) != "WorkerW") return true;
                var dv = Native.FindWindowEx(hwnd, IntPtr.Zero, "SHELLDLL_DefView", null);
                if (dv == IntPtr.Zero) return true;
                defView = dv;
                return false;
            }, IntPtr.Zero);
        }
        if (defView == IntPtr.Zero) return false;

        DefView = defView;
        HostWindow = Native.GetParent(defView);
        ListView = Native.FindWindowEx(defView, IntPtr.Zero, "SysListView32", null);
        InstallWinEventHook();
        if (_wantHidden) HideIcons();
        return HostWindow != IntPtr.Zero;
    }

    /// <summary>Desktop view, icon list and taskbar exist; at logon Explorer creates them one after the other.</summary>
    public bool IsExplorerReady() =>
        Native.FindWindow("Shell_TrayWnd", null) != IntPtr.Zero && Refresh() && ListView != IntPtr.Zero;

    public void SetIconsHidden(bool hidden)
    {
        _wantHidden = hidden;
        if (hidden) HideIcons();
        else RestoreIcons();
    }

    private void HideIcons()
    {
        if (ListView == IntPtr.Zero || !Native.IsWindow(ListView)) return;
        if (Native.IsWindowVisible(ListView))
        {
            Native.ShowWindow(ListView, Native.SW_HIDE);
            _iconsHiddenByUs = true;
        }
        else if (!ExplorerSettings.DesktopIconsSwitchedOff())
        {
            // Hidden, but not by the user's own Explorer setting: left behind by a Paddock that crashed or was killed.
            // Take over responsibility, so the icons come back when this instance ends.
            _iconsHiddenByUs = true;
        }
    }

    /// <summary>Shows Explorer's icons again, but only if Paddock (this or a crashed instance) hid them.</summary>
    public void RestoreIcons()
    {
        if (_iconsHiddenByUs && ListView != IntPtr.Zero && Native.IsWindow(ListView))
            Native.ShowWindow(ListView, Native.SW_SHOWNA);
        _iconsHiddenByUs = false;
    }

    /// <summary>Is the point on the bare desktop (not on a paddock, a window or the taskbar)?</summary>
    public bool IsDesktopAt(Native.POINT pt)
    {
        var hwnd = Native.WindowFromPoint(pt);
        if (hwnd == IntPtr.Zero) return false;
        var root = Native.GetAncestor(hwnd, Native.GA_ROOT);
        Native.GetWindowThreadProcessId(root, out var rootPid);
        Native.GetWindowThreadProcessId(HostWindow, out var shellPid);
        return Core.Layout.DesktopHitTest.IsDesktop(
            hwnd == HostWindow || hwnd == DefView || hwnd == ListView,
            Native.ClassName(root),
            shellPid != 0 && rootPid == shellPid);
    }

    private void InstallWinEventHook()
    {
        RemoveWinEventHook();
        Native.GetWindowThreadProcessId(HostWindow, out var explorerPid);
        _winEventProc = OnWinEvent;
        // Out-of-context: notifications are delivered to our thread, no code runs inside Explorer.
        _winEventHook = Native.SetWinEventHook(Native.EVENT_OBJECT_SHOW, Native.EVENT_OBJECT_SHOW, IntPtr.Zero,
            _winEventProc, explorerPid, 0, Native.WINEVENT_OUTOFCONTEXT);
    }

    private void OnWinEvent(IntPtr hook, uint evt, IntPtr hwnd, int idObject, int idChild, uint thread, uint time)
    {
        // Explorer re-shows the list after refresh/DPI changes; hide it again.
        if (idObject != 0 || hwnd != ListView || !_wantHidden) return; // OBJID_WINDOW only
        Native.ShowWindow(ListView, Native.SW_HIDE);
        _iconsHiddenByUs = true;
    }

    private void RemoveWinEventHook()
    {
        if (_winEventHook != IntPtr.Zero) Native.UnhookWinEvent(_winEventHook);
        _winEventHook = IntPtr.Zero;
    }

    public void Dispose()
    {
        RemoveWinEventHook();
        RestoreIcons();
    }
}
