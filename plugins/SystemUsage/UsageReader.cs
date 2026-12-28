using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace Paddock.Widgets;

/// <summary>
/// Reads the load of this PC from Windows. Loads are averages since the previous reading, so the first one has none.
/// Not thread-safe; reading takes a few milliseconds and belongs off the UI thread.
/// </summary>
internal sealed class UsageReader(bool cpu, bool ram, bool gpu) : IDisposable
{
    private readonly string? _cpuName = cpu ? ReadCpuName() : null;
    private readonly GpuCounters? _gpu = gpu ? new GpuCounters() : null;
    private ulong _lastIdle, _lastTotal;

    /// <summary>Why there are no values for the graphics card, or null.</summary>
    public string? GpuError => _gpu?.Error;

    public List<UsageMetric> Read()
    {
        var metrics = new List<UsageMetric>();
        if (cpu) metrics.Add(new UsageMetric("cpu", "CPU", ReadCpu(), "", _cpuName));
        if (ram) metrics.Add(ReadRam());
        if (_gpu is not null) metrics.AddRange(_gpu.Read());
        return metrics;
    }

    public void Dispose() => _gpu?.Dispose();

    private double? ReadCpu()
    {
        if (!UsageNative.GetSystemTimes(out var idle, out var kernel, out var user)) return null;
        var total = kernel + user; // kernel time includes idle time
        var load = UsageMath.CpuLoad(_lastIdle, _lastTotal, idle, total);
        (_lastIdle, _lastTotal) = (idle, total);
        return load;
    }

    private static UsageMetric ReadRam()
    {
        var m = new UsageNative.MEMORYSTATUSEX { Length = (uint)Marshal.SizeOf<UsageNative.MEMORYSTATUSEX>() };
        return UsageNative.GlobalMemoryStatusEx(ref m)
            ? new UsageMetric("ram", "RAM", m.Load, UsageMath.UsedOf(m.TotalPhys - m.AvailPhys, m.TotalPhys))
            : new UsageMetric("ram", "RAM", null);
    }

    private static string? ReadCpuName()
    {
        try { return (Registry.GetValue(@"HKEY_LOCAL_MACHINE\HARDWARE\DESCRIPTION\System\CentralProcessor\0", "ProcessorNameString", null) as string)?.Trim(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException) { return null; }
    }
}

/// <summary>The performance counters Task Manager uses too: any vendor, no driver tools, no administrator rights.</summary>
internal sealed class GpuCounters : IDisposable
{
    private readonly nint _query, _engines, _memory;
    private IReadOnlyList<GpuAdapter> _adapters = [];
    private HashSet<long>? _known;
    private bool _primed;

    public GpuCounters()
    {
        var status = UsageNative.PdhOpenQuery(null, 0, out _query);
        // English names work on every Windows language.
        if (status == 0) status = UsageNative.PdhAddEnglishCounter(_query, @"\GPU Engine(*)\Utilization Percentage", 0, out _engines);
        if (status != 0) Error = $"PDH 0x{status:X8}"; // before Windows 10 1709, or damaged counters
        else if (UsageNative.PdhAddEnglishCounter(_query, @"\GPU Adapter Memory(*)\Dedicated Usage", 0, out _memory) != 0) _memory = 0;
    }

    public string? Error { get; private set; }

    public List<UsageMetric> Read()
    {
        Dictionary<long, double>? load = null, memory = null;
        if (Error is null && UsageNative.PdhCollectQueryData(_query) == 0)
        {
            if (_primed) load = UsageMath.GpuLoad(Values(_engines));
            if (_memory != 0) memory = UsageMath.GpuMemory(Values(_memory));
            _primed = true;
        }
        // The memory counter lists every card. A change means a card came or went, or the driver restarted (new ids).
        var present = memory?.Keys.ToHashSet() ?? [];
        if (_known is null || !_known.SetEquals(present)) (_adapters, _known) = (Dxgi.Adapters(), present);
        return UsageMath.GpuMetrics(_adapters, load, memory);
    }

    public void Dispose()
    {
        if (_query != 0) UsageNative.PdhCloseQuery(_query);
    }

    private static List<KeyValuePair<string, double>> Values(nint counter)
    {
        var result = new List<KeyValuePair<string, double>>();
        uint size = 0;
        // Asks for the size first. No instances or no second reading yet is an error code as well: no values.
        if (UsageNative.PdhGetFormattedCounterArray(counter, UsageNative.FormatDouble, ref size, out _, 0) != UsageNative.MoreData) return result;
        var buffer = Marshal.AllocHGlobal((int)size);
        try
        {
            if (UsageNative.PdhGetFormattedCounterArray(counter, UsageNative.FormatDouble, ref size, out var count, buffer) != 0) return result;
            var step = Marshal.SizeOf<UsageNative.CounterItem>();
            for (var i = 0; i < count; i++)
            {
                var item = Marshal.PtrToStructure<UsageNative.CounterItem>(buffer + i * step);
                if (item.Value.Status <= 1 && Marshal.PtrToStringUni(item.Name) is { } name) result.Add(new(name, item.Value.Double)); // 0 valid, 1 new
            }
        }
        finally { Marshal.FreeHGlobal(buffer); }
        return result;
    }
}

/// <summary>Names and memory sizes of the graphics cards, in Windows' order.</summary>
internal static class Dxgi
{
    private const uint SoftwareAdapter = 2;

    public static List<GpuAdapter> Adapters()
    {
        var result = new List<GpuAdapter>();
        var id = typeof(IDXGIFactory1).GUID;
        if (CreateDXGIFactory1(ref id, out var factory) < 0) return result;
        try
        {
            for (uint i = 0; factory.EnumAdapters1(i, out var adapter) >= 0; i++)
            {
                try
                {
                    if (adapter.GetDesc1(out var d) < 0 || (d.Flags & SoftwareAdapter) != 0) continue;
                    var luid = (long)d.LuidHigh << 32 | d.LuidLow;
                    if (result.All(a => a.Id != luid)) result.Add(new GpuAdapter(luid, d.Description.Trim(), d.DedicatedVideoMemory));
                }
                finally { Marshal.ReleaseComObject(adapter); }
            }
        }
        finally { Marshal.ReleaseComObject(factory); }
        return result;
    }

    [DllImport("dxgi.dll")] private static extern int CreateDXGIFactory1(ref Guid riid, out IDXGIFactory1 factory);

    // Only the last method of each is used; the others keep its place in the vtable.
    [ComImport, Guid("770aae78-f26f-4dba-a829-253c83d1b387"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IDXGIFactory1
    {
        void SetPrivateData(); void SetPrivateDataInterface(); void GetPrivateData(); void GetParent();
        void EnumAdapters(); void MakeWindowAssociation(); void GetWindowAssociation(); void CreateSwapChain(); void CreateSoftwareAdapter();
        [PreserveSig] int EnumAdapters1(uint index, out IDXGIAdapter1 adapter);
    }

    [ComImport, Guid("29038f61-3839-4626-91fd-086879011a05"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IDXGIAdapter1
    {
        void SetPrivateData(); void SetPrivateDataInterface(); void GetPrivateData(); void GetParent();
        void EnumOutputs(); void GetDesc(); void CheckInterfaceSupport();
        [PreserveSig] int GetDesc1(out DXGI_ADAPTER_DESC1 desc);
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct DXGI_ADAPTER_DESC1
    {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Description;
        public uint VendorId, DeviceId, SubSysId, Revision;
        public nuint DedicatedVideoMemory, DedicatedSystemMemory, SharedSystemMemory;
        public uint LuidLow;
        public int LuidHigh;
        public uint Flags;
    }
}

internal static class UsageNative
{
    public const uint FormatDouble = 0x200, MoreData = 0x800007D2;

    [StructLayout(LayoutKind.Sequential)]
    public struct MEMORYSTATUSEX
    {
        public uint Length, Load;
        public ulong TotalPhys, AvailPhys, TotalPageFile, AvailPageFile, TotalVirtual, AvailVirtual, AvailExtendedVirtual;
    }

    [StructLayout(LayoutKind.Sequential)] public struct CounterValue { public uint Status; public double Double; }
    [StructLayout(LayoutKind.Sequential)] public struct CounterItem { public nint Name; public CounterValue Value; }

    [DllImport("kernel32.dll")] public static extern bool GetSystemTimes(out ulong idle, out ulong kernel, out ulong user);
    [DllImport("kernel32.dll")] public static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX status);

    [DllImport("pdh.dll", CharSet = CharSet.Unicode, EntryPoint = "PdhOpenQueryW")] public static extern uint PdhOpenQuery(string? source, nint user, out nint query);
    [DllImport("pdh.dll", CharSet = CharSet.Unicode, EntryPoint = "PdhAddEnglishCounterW")] public static extern uint PdhAddEnglishCounter(nint query, string path, nint user, out nint counter);
    [DllImport("pdh.dll")] public static extern uint PdhCollectQueryData(nint query);
    [DllImport("pdh.dll", EntryPoint = "PdhGetFormattedCounterArrayW")] public static extern uint PdhGetFormattedCounterArray(nint counter, uint format, ref uint size, out uint count, nint buffer);
    [DllImport("pdh.dll")] public static extern uint PdhCloseQuery(nint query);
}
