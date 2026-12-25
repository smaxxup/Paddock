using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Net.Http;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Windows.Media;
using System.Windows.Threading;

namespace Paddock.Widgets;

public enum ProbeState { Pending, Up, Slow, Down }

public sealed class TargetStatus : Observable
{
    private ProbeState _state = ProbeState.Pending;
    private string _detail = "…";

    public ProbeTarget Target { get; }
    public string Name => string.IsNullOrWhiteSpace(Target.Name) ? Target.Address : Target.Name;
    public string KindLabel => Target.Kind.ToString().ToUpperInvariant();

    public TargetStatus(ProbeTarget target) => Target = target;

    private static readonly Brush Up = Frozen(0x3D, 0xDC, 0x84), Slow = Frozen(0xFF, 0xC1, 0x07), Down = Frozen(0xFF, 0x52, 0x52);

    private static Brush Frozen(byte r, byte g, byte b)
    {
        var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
        brush.Freeze();
        return brush;
    }

    public ProbeState State { get => _state; set { if (Set(ref _state, value)) Raise(nameof(Dot)); } }
    public string Detail { get => _detail; set => Set(ref _detail, value); }

    public Brush Dot => State switch
    {
        ProbeState.Up => Up,
        ProbeState.Slow => Slow,
        ProbeState.Down => Down,
        _ => Brushes.Gray,
    };
}

/// <summary>Homelab widget: reachability probes, local CPU/RAM, notes. All checks run off the UI thread.</summary>
public sealed class HomelabViewModel : Observable, IDisposable
{
    private static readonly HttpClient Http = new(new SocketsHttpHandler { PooledConnectionLifetime = TimeSpan.FromMinutes(5) })
    {
        DefaultRequestHeaders = { { "User-Agent", "Paddock-Homelab-Widget" } },
    };

    private readonly DispatcherTimer _statsTimer;
    private CancellationTokenSource _cts = new();
    private ulong _lastIdle, _lastTotal;
    private string _cpu = "–", _ram = "–";

    public HomelabConfig Config { get; private set; }
    public ObservableCollection<TargetStatus> Targets { get; } = [];
    public string Cpu { get => _cpu; private set => Set(ref _cpu, value); }
    public string Ram { get => _ram; private set => Set(ref _ram, value); }
    public bool ShowStats => Config.ShowSystemStats;
    public string Notes => Config.Notes;
    public bool HasNotes => !string.IsNullOrWhiteSpace(Config.Notes);

    public HomelabViewModel(HomelabConfig config)
    {
        Config = config;
        _statsTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        _statsTimer.Tick += (_, _) => UpdateStats();
        Apply(config);
    }

    public void Apply(HomelabConfig config)
    {
        Config = config;
        _cts.Cancel();
        _cts = new CancellationTokenSource();
        Targets.Clear();
        foreach (var t in config.Targets) Targets.Add(new TargetStatus(t));
        Raise(nameof(ShowStats));
        Raise(nameof(Notes));
        Raise(nameof(HasNotes));
        if (_paused) return;

        if (config.ShowSystemStats) { UpdateStats(); _statsTimer.Start(); }
        else _statsTimer.Stop();

        if (Targets.Count > 0) _ = ProbeLoop(Targets.ToList(), TimeSpan.FromSeconds(Math.Max(5, config.ProbeIntervalSeconds)), _cts.Token);
    }

    private bool _paused;

    /// <summary>Gaming mode / hidden: stop all probes and timers; resuming probes once immediately.</summary>
    public void SetPaused(bool paused)
    {
        if (_paused == paused) return;
        _paused = paused;
        if (paused)
        {
            _cts.Cancel();
            _statsTimer.Stop();
        }
        else Apply(Config);
    }

    private static async Task ProbeLoop(List<TargetStatus> targets, TimeSpan interval, CancellationToken ct)
    {
        using var timer = new PeriodicTimer(interval);
        do
        {
            await Task.WhenAll(targets.Select(t => ProbeOne(t, ct)));
        } while (await SafeWait(timer, ct));
    }

    private static async Task<bool> SafeWait(PeriodicTimer timer, CancellationToken ct)
    {
        try { return await timer.WaitForNextTickAsync(ct); }
        catch (OperationCanceledException) { return false; }
    }

    private static async Task ProbeOne(TargetStatus status, CancellationToken ct)
    {
        var t = status.Target;
        var sw = Stopwatch.StartNew();
        ProbeState state;
        string detail;
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(Math.Max(250, t.TimeoutMs));
            switch (t.Kind)
            {
                case ProbeKind.Ping:
                    using (var ping = new Ping())
                    {
                        var reply = await ping.SendPingAsync(t.Address, TimeSpan.FromMilliseconds(t.TimeoutMs), cancellationToken: timeout.Token);
                        (state, detail) = reply.Status == IPStatus.Success
                            ? (Grade(reply.RoundtripTime, 150), $"{reply.RoundtripTime} ms")
                            : (ProbeState.Down, reply.Status.ToString());
                    }
                    break;
                case ProbeKind.Http:
                    using (var req = new HttpRequestMessage(HttpMethod.Get, t.Address))
                    using (var resp = await Http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, timeout.Token))
                    {
                        var ms = sw.ElapsedMilliseconds;
                        var code = (int)resp.StatusCode;
                        (state, detail) = code < 400 ? (Grade(ms, 1000), $"{code} · {ms} ms") : (ProbeState.Down, $"HTTP {code}");
                    }
                    break;
                default:
                    var (host, port) = SplitHostPort(t.Address);
                    using (var tcp = new TcpClient())
                    {
                        await tcp.ConnectAsync(host, port, timeout.Token);
                        var ms = sw.ElapsedMilliseconds;
                        (state, detail) = (Grade(ms, 300), $":{port} · {ms} ms");
                    }
                    break;
            }
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { (state, detail) = (ProbeState.Down, "Timeout"); }
        catch (OperationCanceledException) { return; }
        catch (Exception ex) when (ex is PingException or HttpRequestException or SocketException or InvalidOperationException or ArgumentException or UriFormatException or FormatException)
        {
            (state, detail) = (ProbeState.Down, (ex.InnerException ?? ex).Message.Split('\n')[0].Trim());
        }

        System.Windows.Application.Current?.Dispatcher.BeginInvoke(() =>
        {
            status.State = state;
            status.Detail = detail;
        });
    }

    private static ProbeState Grade(long ms, long slowAboveMs) => ms > slowAboveMs ? ProbeState.Slow : ProbeState.Up;

    private static (string Host, int Port) SplitHostPort(string address)
    {
        var idx = address.LastIndexOf(':');
        if (idx <= 0 || !int.TryParse(address[(idx + 1)..], out var port)) throw new FormatException(L.T("Adresse muss host:port sein.", "The address must be host:port."));
        return (address[..idx].Trim('[', ']'), port);
    }

    private void UpdateStats()
    {
        if (Native.GetSystemTimes(out var idle, out var kernel, out var user))
        {
            var total = kernel.Value + user.Value; // kernel time includes idle time
            if (_lastTotal != 0 && total > _lastTotal)
            {
                var busy = 1 - (idle.Value - _lastIdle) / (double)(total - _lastTotal);
                Cpu = $"{Math.Clamp(busy, 0, 1) * 100:0} %";
            }
            (_lastIdle, _lastTotal) = (idle.Value, total);
        }

        var mem = new Native.MEMORYSTATUSEX { dwLength = (uint)Marshal.SizeOf<Native.MEMORYSTATUSEX>() };
        if (Native.GlobalMemoryStatusEx(ref mem))
        {
            var used = (mem.ullTotalPhys - mem.ullAvailPhys) / 1024d / 1024 / 1024;
            Ram = $"{used:0.0} / {mem.ullTotalPhys / 1024d / 1024 / 1024:0} GB ({mem.dwMemoryLoad} %)";
        }
    }

    public void Dispose()
    {
        _cts.Cancel();
        _statsTimer.Stop();
    }
}
