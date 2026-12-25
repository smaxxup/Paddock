using System.Runtime.InteropServices;
using Paddock.App.Interop;
using Paddock.Core.Layout;

namespace Paddock.App.Desktop;

/// <summary>
/// Global low-level mouse hook (runs in our process, nothing is loaded into others) that detects
/// two gestures on the bare desktop: double-click (hide/show all) and right-button drag (create paddock).
/// A plain right click is replayed untouched so Explorer's desktop menu keeps working.
/// </summary>
internal sealed class DesktopGestures : IDisposable
{
    private readonly DesktopHost _host;
    private readonly Native.LowLevelProc _proc;
    private IntPtr _hook;

    private uint _lastClickTime;
    private Native.POINT _lastClickPt;

    private bool _rightPending, _rightDragging, _replaying;
    private Native.POINT _rightStart;

    public bool DoubleClickEnabled { get; set; } = true;
    public bool RightDragEnabled { get; set; } = true;

    public event Action? DesktopDoubleClick;
    /// <summary>Live rectangle while dragging (null when finished/cancelled) and the final rectangle.</summary>
    public event Action<PixelRect?>? DragUpdated;
    public event Action<PixelRect>? DragCompleted;

    public DesktopGestures(DesktopHost host)
    {
        _host = host;
        _proc = HookProc;
    }

    public void Start()
    {
        if (_hook != IntPtr.Zero) return;
        _hook = Native.SetWindowsHookEx(Native.WH_MOUSE_LL, _proc, Native.GetModuleHandle(null), 0);
    }

    private IntPtr HookProc(int code, IntPtr wParam, IntPtr lParam)
    {
        if (code < 0) return Native.CallNextHookEx(_hook, code, wParam, lParam);
        var data = Marshal.PtrToStructure<Native.MSLLHOOKSTRUCT>(lParam);
        var msg = (int)wParam;

        // Our own replayed click must pass straight through.
        if (_replaying && (data.flags & Native.LLMHF_INJECTED) != 0 && msg is Native.WM_RBUTTONDOWN or Native.WM_RBUTTONUP)
        {
            if (msg == Native.WM_RBUTTONUP) _replaying = false;
            return Native.CallNextHookEx(_hook, code, wParam, lParam);
        }

        switch (msg)
        {
            case Native.WM_LBUTTONDOWN when DoubleClickEnabled:
                if (_host.IsDesktopAt(data.pt))
                {
                    var dt = data.time - _lastClickTime;
                    if (dt <= Native.GetDoubleClickTime()
                        && Math.Abs(data.pt.X - _lastClickPt.X) <= Native.GetSystemMetrics(Native.SM_CXDOUBLECLK) / 2
                        && Math.Abs(data.pt.Y - _lastClickPt.Y) <= Native.GetSystemMetrics(Native.SM_CYDOUBLECLK) / 2)
                    {
                        _lastClickTime = 0;
                        DesktopDoubleClick?.Invoke();
                    }
                    else
                    {
                        _lastClickTime = data.time;
                        _lastClickPt = data.pt;
                    }
                }
                break;

            case Native.WM_RBUTTONDOWN when RightDragEnabled && _host.IsDesktopAt(data.pt):
                // Hold the press back until we know whether it becomes a drag.
                _rightPending = true;
                _rightDragging = false;
                _rightStart = data.pt;
                return 1;

            case Native.WM_MOUSEMOVE when _rightPending:
                if (!_rightDragging
                    && (Math.Abs(data.pt.X - _rightStart.X) > Native.GetSystemMetrics(Native.SM_CXDRAG) * 2
                        || Math.Abs(data.pt.Y - _rightStart.Y) > Native.GetSystemMetrics(Native.SM_CYDRAG) * 2))
                    _rightDragging = true;
                if (_rightDragging) DragUpdated?.Invoke(RectFrom(_rightStart, data.pt));
                break;

            case Native.WM_RBUTTONUP when _rightPending:
                _rightPending = false;
                if (_rightDragging)
                {
                    _rightDragging = false;
                    DragUpdated?.Invoke(null);
                    var rect = RectFrom(_rightStart, data.pt);
                    if (rect.Width > 40 && rect.Height > 40) DragCompleted?.Invoke(rect);
                    return 1; // swallow: no context menu after a drag
                }
                ReplayRightClick();
                return 1;
        }
        return Native.CallNextHookEx(_hook, code, wParam, lParam);
    }

    private void ReplayRightClick()
    {
        _replaying = true;
        var size = Marshal.SizeOf<Native.INPUT>();
        Native.SendInput(2,
        [
            new Native.INPUT { type = Native.INPUT_MOUSE, mi = new Native.MOUSEINPUT { dwFlags = Native.MOUSEEVENTF_RIGHTDOWN } },
            new Native.INPUT { type = Native.INPUT_MOUSE, mi = new Native.MOUSEINPUT { dwFlags = Native.MOUSEEVENTF_RIGHTUP } },
        ], size);
    }

    private static PixelRect RectFrom(Native.POINT a, Native.POINT b) =>
        new(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Abs(a.X - b.X), Math.Abs(a.Y - b.Y));

    public void Dispose()
    {
        if (_hook != IntPtr.Zero) Native.UnhookWindowsHookEx(_hook);
        _hook = IntPtr.Zero;
    }
}
