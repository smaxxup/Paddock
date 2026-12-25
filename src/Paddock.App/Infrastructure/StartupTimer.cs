using System.Diagnostics;

namespace Paddock.App.Infrastructure;

/// <summary>Durations of the startup phases for the log, so slow starts on other PCs can be diagnosed.</summary>
internal sealed class StartupTimer
{
    private readonly Stopwatch _watch = Stopwatch.StartNew();
    private readonly List<(string Phase, long Ms)> _phases = [];
    private long _last;

    public void Mark(string phase)
    {
        var now = _watch.ElapsedMilliseconds;
        _phases.Add((phase, now - _last));
        _last = now;
    }

    public string Summary()
    {
        // Time from process start to Start(): .NET runtime, single-file extraction, WPF.
        var sinceProcess = (long)(DateTime.Now - Process.GetCurrentProcess().StartTime).TotalMilliseconds;
        var runtime = sinceProcess - _watch.ElapsedMilliseconds;
        var parts = _phases.Where(p => p.Ms >= 20).Select(p => $"{p.Phase} {p.Ms} ms");
        return L.T($"Start bis erstes Bild: {sinceProcess} ms (Laufzeit {runtime} ms; {string.Join(" · ", parts)}; Rest {_watch.ElapsedMilliseconds - _last} ms)",
            $"Start to first frame: {sinceProcess} ms (runtime {runtime} ms; {string.Join(" · ", parts)}; rest {_watch.ElapsedMilliseconds - _last} ms)");
    }
}
