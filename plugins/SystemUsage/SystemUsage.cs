using System.Globalization;
using System.Text.RegularExpressions;
using Paddock.Plugins;

namespace Paddock.Widgets;

public sealed class SystemUsageConfig
{
    public bool ShowCpu { get; set; } = true;
    public bool ShowRam { get; set; } = true;
    public bool ShowGpu { get; set; } = true;
    public bool ShowHistory { get; set; } = true;
    public double IntervalSeconds { get; set; } = 2;
    public double WarnAt { get; set; } = 80;
    public double CritAt { get; set; } = 95;

    public TimeSpan Interval => TimeSpan.FromSeconds(double.IsNaN(IntervalSeconds) ? 2 : Math.Clamp(IntervalSeconds, 1, 3600));
}

/// <param name="Percent">0..100, or null if not known (yet).</param>
/// <param name="Detail">Shown between name and percentage, e.g. "14.2 / 32 GB".</param>
/// <param name="Device">Name of the hardware for the tooltip.</param>
public sealed record UsageMetric(string Key, string Label, double? Percent, string Detail = "", string? Device = null)
{
    public string PercentText => Percent is { } p ? $"{p:0} %" : "–";

    public WidgetLevel Level(SystemUsageConfig config) =>
        Percent is not { } p ? WidgetLevel.None : p >= config.CritAt ? WidgetLevel.Critical : p >= config.WarnAt ? WidgetLevel.Warning : WidgetLevel.Ok;
}

/// <param name="Id">The adapter's LUID; new after every start of Windows or the driver.</param>
public sealed record GpuAdapter(long Id, string Name, ulong Memory);

public static partial class UsageMath
{
    /// <summary>Integrated graphics reserve only a little memory of their own; its fill level says nothing.</summary>
    private const ulong MinOwnMemory = 512UL << 20;

    // "pid_16840_luid_0x00000000_0x0001A2B3_phys_0_eng_0_engtype_3d" (GPU Engine), "luid_0x00000000_0x0001A2B3_phys_0" (GPU Adapter Memory)
    [GeneratedRegex(@"luid_0x([0-9a-f]{1,8})_0x([0-9a-f]{1,8})(_phys_\d+(?:_eng_\d+)?)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Instance();

    /// <summary>
    /// Load per graphics card like in Task Manager: Windows counts every process on every engine (3D, copy, video, …) separately.
    /// Processes add up within an engine; the busiest engine counts for the card.
    /// </summary>
    public static Dictionary<long, double> GpuLoad(IEnumerable<KeyValuePair<string, double>> engines) =>
        Sum(engines).GroupBy(e => e.Key.Id).ToDictionary(g => g.Key, g => Math.Clamp(g.Max(e => e.Value), 0, 100));

    /// <summary>Used memory in bytes per graphics card.</summary>
    public static Dictionary<long, double> GpuMemory(IEnumerable<KeyValuePair<string, double>> adapters) =>
        Sum(adapters).GroupBy(e => e.Key.Id).ToDictionary(g => g.Key, g => g.Sum(e => e.Value));

    private static Dictionary<(long Id, string Part), double> Sum(IEnumerable<KeyValuePair<string, double>> counters)
    {
        var sums = new Dictionary<(long, string), double>();
        foreach (var (name, value) in counters)
        {
            if (Instance().Match(name) is not { Success: true } m) continue;
            var key = (Hex(m.Groups[1].Value) << 32 | Hex(m.Groups[2].Value), m.Groups[3].Value);
            sums[key] = sums.GetValueOrDefault(key) + value;
        }
        return sums;
    }

    private static long Hex(string s) => uint.Parse(s, NumberStyles.HexNumber, CultureInfo.InvariantCulture);

    /// <param name="load">Null: Windows provides no values (yet). A card that is missing in it is idle.</param>
    public static List<UsageMetric> GpuMetrics(IReadOnlyList<GpuAdapter> adapters, Dictionary<long, double>? load, Dictionary<long, double>? memory)
    {
        if (adapters.Count == 0) return [new UsageMetric("gpu", "GPU", null, L.T("nicht gefunden", "not found"))];
        return adapters.Select((a, i) => new UsageMetric(
            i == 0 ? "gpu" : $"gpu{i + 1}",
            adapters.Count == 1 ? "GPU" : $"GPU {i + 1}",
            load is null ? null : load.GetValueOrDefault(a.Id),
            a.Memory >= MinOwnMemory && memory is not null && memory.TryGetValue(a.Id, out var used) ? UsedOf(used, a.Memory) : "",
            a.Name)).ToList();
    }

    public static string UsedOf(double usedBytes, double totalBytes) => $"{usedBytes / (1 << 30):0.0} / {totalBytes / (1 << 30):0} GB";

    /// <summary>Share of time the processor was busy between two readings; null without a usable earlier one.</summary>
    public static double? CpuLoad(ulong lastIdle, ulong lastTotal, ulong idle, ulong total) =>
        lastTotal == 0 || total <= lastTotal || idle < lastIdle ? null : Math.Clamp(1 - (idle - lastIdle) / (double)(total - lastTotal), 0, 1) * 100;
}
