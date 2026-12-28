using Paddock.Plugins;
using Paddock.Widgets;

namespace Paddock.Core.Tests;

public class SystemUsageTests
{
    private const long Card = 0x15FC3943, Onboard = 0x1_0000ABCD;

    private static KeyValuePair<string, double> Engine(int pid, string luid, int engine, string type, double value) =>
        new($"pid_{pid}_luid_{luid}_phys_0_eng_{engine}_engtype_{type}", value);

    [Fact]
    public void GpuLoad_AddsProcessesAndTakesTheBusiestEngine()
    {
        var load = UsageMath.GpuLoad([
            Engine(1, "0x00000000_0x15fc3943", 0, "3d", 30), Engine(2, "0x00000000_0x15FC3943", 0, "3D", 25),
            Engine(1, "0x00000000_0x15fc3943", 9, "copy", 40), Engine(1, "0x00000001_0x0000ABCD", 0, "3d", 70),
            Engine(2, "0x00000001_0x0000ABCD", 0, "3d", 60), new("_total", 99),
        ]);
        Assert.Equal(2, load.Count);
        Assert.Equal(55, load[Card]);
        Assert.Equal(100, load[Onboard]); // rounding of many processes can exceed 100
    }

    [Fact]
    public void GpuMetrics_OneCard()
    {
        var memory = UsageMath.GpuMemory([new("luid_0x00000000_0x15fc3943_phys_0", 5.0 * (1 << 30)), new("luid_0x00000000_0x00018d01_phys_0", 0)]);
        var gpu = Assert.Single(UsageMath.GpuMetrics([new(Card, "RTX", 11UL << 30)], new() { [Card] = 12.4 }, memory));
        Assert.Equal(("gpu", "GPU", "12 %", "RTX"), (gpu.Key, gpu.Label, gpu.PercentText, gpu.Device));
        Assert.Equal($"{5.0:0.0} / 11 GB", gpu.Detail);
    }

    [Fact]
    public void GpuMetrics_SeveralCardsIdleAndUnknown()
    {
        GpuAdapter[] cards = [new(Card, "RTX", 11UL << 30), new(Onboard, "UHD", 128UL << 20)];
        var idle = UsageMath.GpuMetrics(cards, [], new() { [Onboard] = 1e8 });
        Assert.Equal(["gpu GPU 1 0 % ", "gpu2 GPU 2 0 % "], idle.Select(g => $"{g.Key} {g.Label} {g.PercentText} {g.Detail}"));
        Assert.All(UsageMath.GpuMetrics(cards, null, null), g => Assert.Null(g.Percent));
        Assert.Null(Assert.Single(UsageMath.GpuMetrics([], [], [])).Percent);
    }

    [Fact]
    public void CpuLoad_BetweenTwoReadings()
    {
        Assert.Null(UsageMath.CpuLoad(0, 0, 50, 100));
        Assert.Null(UsageMath.CpuLoad(50, 100, 50, 100));
        Assert.Equal(25, UsageMath.CpuLoad(100, 1000, 175, 1100));
    }

    [Fact]
    public void Level_FollowsTheThresholds() =>
        Assert.Equal([WidgetLevel.None, WidgetLevel.Ok, WidgetLevel.Warning, WidgetLevel.Critical],
            new double?[] { null, 79, 80, 95 }.Select(p => new UsageMetric("cpu", "CPU", p).Level(new())));

    [Theory]
    [InlineData(0, 1)]
    [InlineData(double.NaN, 2)]
    [InlineData(5, 5)]
    [InlineData(1e300, 3600)]
    public void Interval_IsSensible(double seconds, double expected) =>
        Assert.Equal(expected, new SystemUsageConfig { IntervalSeconds = seconds }.Interval.TotalSeconds);
}
