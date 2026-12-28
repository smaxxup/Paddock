using System.Windows.Threading;
using Paddock.App.Infrastructure;
using Paddock.App.Interop;
using Paddock.Core.Layout;

namespace Paddock.App.Desktop;

/// <summary>
/// Optional diagnosis (settings.logWindowOrder) for paddocks that end up in front of open windows. Writes every reorder of a
/// paddock and the state after each window switch to paddock.log. It only watches and never changes the order. Window classes
/// only, no titles: those contain file names. All members run on the UI thread.
/// </summary>
internal static class WindowOrderLog
{
    private static readonly HashSet<IntPtr> Paddocks = [];
    private static readonly RepeatFilter Repeats = new();
    private static readonly List<IntPtr> Hooks = [];
    private static readonly Native.WinEventProc Proc = OnWinEvent; // keep the delegate alive while hooked
    private static DispatcherTimer? _settle;

    public static bool Enabled => Hooks.Count > 0;

    public static void Register(IntPtr paddock) => Paddocks.Add(paddock);
    public static void Unregister(IntPtr paddock) => Paddocks.Remove(paddock);

    public static void SetEnabled(bool on)
    {
        if (on == Enabled) return;
        if (!on)
        {
            foreach (var hook in Hooks) Native.UnhookWinEvent(hook);
            Hooks.Clear();
            _settle?.Stop();
            Write(L.T("Protokoll aus.", "log off."));
            return;
        }
        // The order is final only a moment after the event; several events of one switch give one state line.
        _settle ??= CreateSettleTimer();
        foreach (var (min, max) in new[] { (Native.EVENT_SYSTEM_FOREGROUND, Native.EVENT_SYSTEM_FOREGROUND), (Native.EVENT_SYSTEM_MINIMIZESTART, Native.EVENT_SYSTEM_MINIMIZEEND) })
        {
            // Out-of-context, like DesktopHost: delivered to our thread, no code runs in other processes.
            var hook = Native.SetWinEventHook(min, max, IntPtr.Zero, Proc, 0, 0, Native.WINEVENT_OUTOFCONTEXT);
            if (hook != IntPtr.Zero) Hooks.Add(hook);
        }
        Repeats.Reset();
        Write(L.T("Protokoll an.", "log on."));
    }

    /// <summary>What the paddocks are attached to and the monitors they are on; after start, Explorer restart and display changes.</summary>
    public static void Setup(string cause, string attachMode, IntPtr desktop, IReadOnlyCollection<MonitorInfo> monitors)
    {
        if (!Enabled) return;
        Write($"{cause}; attachMode={attachMode}, desktop={Describe(desktop)}, paddocks={Paddocks.Count}, monitors={MonitorSignature.Compute(monitors)}");
        _settle!.Stop();
        _settle.Start();
    }

    public static void Note(string text)
    {
        if (Enabled) Write(text);
    }

    /// <summary>A reorder of a paddock, as requested, and what the paddock made of it.</summary>
    public static void Reorder(IntPtr paddock, in Native.WINDOWPOS requested, bool ownedByDesktop, string answer)
    {
        if (!Enabled) return;
        var owner = ownedByDesktop ? $"Desktop (owner {Describe(Native.GetWindow(paddock, Native.GW_OWNER))})" : "BottomMost";
        var line = $"paddock 0x{paddock:X}: insertAfter={DescribePosition(requested.hwndInsertAfter)}, flags={WindowOrder.Flags(requested.flags)}, foreground={Describe(Native.GetForegroundWindow())}, attached={owner} -> {answer}";
        if (Repeats.IsNew(line)) Write(line);
    }

    private static void OnWinEvent(IntPtr hook, uint evt, IntPtr hwnd, int idObject, int idChild, uint thread, uint time)
    {
        if (!Enabled || idObject != 0) return; // OBJID_WINDOW only
        var name = evt switch
        {
            Native.EVENT_SYSTEM_FOREGROUND => "foreground",
            Native.EVENT_SYSTEM_MINIMIZESTART => "minimize",
            _ => "restore",
        };
        Write($"{name}: {Describe(hwnd)}");
        _settle!.Stop();
        _settle.Start();
    }

    private static DispatcherTimer CreateSettleTimer()
    {
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(300) };
        timer.Tick += (_, _) => { timer.Stop(); WriteState(); };
        return timer;
    }

    private static void WriteState()
    {
        var windows = new List<OrderedWindow>();
        Native.EnumWindows((hwnd, _) =>
        {
            if (!Native.IsWindowVisible(hwnd) || Native.IsIconic(hwnd) || Native.IsCloaked(hwnd)) return true;
            Native.GetWindowRect(hwnd, out var r);
            windows.Add(new OrderedWindow(Native.ClassName(hwnd), Paddocks.Contains(hwnd), DesktopLevel.IsApplication(hwnd), new PixelRect(r.Left, r.Top, r.Width, r.Height)));
            return true;
        }, IntPtr.Zero);

        var foreground = Native.GetForegroundWindow();
        var covered = WindowOrder.CoveredByPaddocks(windows);
        var skipped = Repeats.Reset();
        var line = $"state: foreground={Describe(foreground)}, paddocks={windows.Count(w => w.IsPaddock)}, in front of {covered.Count} window(s) [{string.Join(", ", covered.Take(10))}]" +
                   (skipped > 0 ? $", {skipped} repeated reorder(s) left out" : "");
        // With the desktop itself in front (Win+D), that is how it should be.
        if (covered.Count > 0 && !DesktopLevel.IsDesktop(foreground)) Log.Warn(Prefix + line);
        else Write(line);
    }

    private static string DescribePosition(IntPtr after) => after.ToInt64() switch
    {
        0 => "TOP",
        1 => "BOTTOM",
        -1 => "TOPMOST",
        -2 => "NOTOPMOST",
        _ => Describe(after),
    };

    private static string Describe(IntPtr hwnd) =>
        hwnd == IntPtr.Zero ? "none" : (Paddocks.Contains(hwnd) ? "paddock" : WindowOrder.ShortClass(Native.ClassName(hwnd))) + $" 0x{hwnd:X}";

    private static string Prefix => L.T("Fensterreihenfolge: ", "Window order: ");
    private static void Write(string text) => Log.Info(Prefix + text);
}
