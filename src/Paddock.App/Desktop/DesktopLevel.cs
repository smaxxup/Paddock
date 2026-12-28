using Paddock.App.Interop;
using Paddock.Core.Layout;

namespace Paddock.App.Desktop;

/// <summary>Is a paddock where it belongs: above the desktop window that owns it, below all applications?</summary>
internal static class DesktopLevel
{
    private const int MaxWindows = 5000; // the order may change while it is read: never walk in circles

    /// <summary>Should the paddock ignore that Windows moves it together with another window of the same owner?</summary>
    public static bool StaysInPlace(IntPtr paddock) =>
        WindowOrder.StaysInPlace(IsDesktop(Native.GetForegroundWindow()), Below(paddock, Native.GetWindow(paddock, Native.GW_OWNER)));

    private static IEnumerable<LowerWindow> Below(IntPtr paddock, IntPtr desktop) =>
        Walk(paddock, Native.GW_HWNDNEXT).Select(w => w == desktop ? LowerWindow.Desktop : IsApplication(w) ? LowerWindow.Application : LowerWindow.Other);

    public static bool IsBehindDesktop(IntPtr paddock) =>
        Walk(paddock, Native.GW_HWNDPREV).Contains(Native.GetWindow(paddock, Native.GW_OWNER));

    private static IEnumerable<IntPtr> Walk(IntPtr from, uint direction)
    {
        var hwnd = from;
        for (var i = 0; i < MaxWindows && (hwnd = Native.GetWindow(hwnd, direction)) != IntPtr.Zero; i++) yield return hwnd;
    }

    public static bool IsDesktop(IntPtr hwnd) => Native.ClassName(hwnd) is "Progman" or "WorkerW";

    /// <summary>A visible application window: not minimized, always on top, a tool window or part of the shell.</summary>
    public static bool IsApplication(IntPtr hwnd)
    {
        if (!Native.IsWindowVisible(hwnd) || Native.IsIconic(hwnd) || IsDesktop(hwnd)) return false;
        const long special = Native.WS_EX_TOOLWINDOW | Native.WS_EX_TOPMOST | Native.WS_EX_NOACTIVATE;
        return (Native.GetWindowLongPtr(hwnd, Native.GWL_EXSTYLE).ToInt64() & special) == 0
               && Native.GetWindowRect(hwnd, out var r) && r is { Width: > 0, Height: > 0 } && !Native.IsCloaked(hwnd);
    }
}
