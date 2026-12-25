using System.Runtime.InteropServices;
using Paddock.App.Interop;
using Paddock.Core.Layout;

namespace Paddock.App.Desktop;

internal static class MonitorService
{
    private const int MONITORINFOF_PRIMARY = 1, MDT_EFFECTIVE_DPI = 0;

    public static List<MonitorInfo> GetMonitors()
    {
        var list = new List<MonitorInfo>();
        Native.EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (IntPtr hMon, IntPtr _, ref Native.RECT _, IntPtr _) =>
        {
            var info = new Native.MONITORINFOEX { cbSize = Marshal.SizeOf<Native.MONITORINFOEX>() };
            if (!Native.GetMonitorInfo(hMon, ref info)) return true;
            var scale = Native.GetDpiForMonitor(hMon, MDT_EFFECTIVE_DPI, out var dpi, out _) == 0 ? dpi / 96d : 1d;
            list.Add(new MonitorInfo(
                info.szDevice,
                ToRect(info.rcMonitor),
                ToRect(info.rcWork),
                scale,
                (info.dwFlags & MONITORINFOF_PRIMARY) != 0));
            return true;
        }, IntPtr.Zero);
        return list;
    }

    private static PixelRect ToRect(Native.RECT r) => new(r.Left, r.Top, r.Width, r.Height);
}
