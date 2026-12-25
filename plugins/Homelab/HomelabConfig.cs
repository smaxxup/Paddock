namespace Paddock.Widgets;

public sealed class HomelabConfig
{
    public bool ShowSystemStats { get; set; } = true;
    public int ProbeIntervalSeconds { get; set; } = 30;
    public List<ProbeTarget> Targets { get; set; } = [];
    public string Notes { get; set; } = "";
}

public enum ProbeKind { Ping, Http, Tcp }

public sealed class ProbeTarget
{
    public string Name { get; set; } = "";
    public ProbeKind Kind { get; set; } = ProbeKind.Ping;

    /// <summary>Host name/IP for Ping, URL for Http, host:port for Tcp.</summary>
    public string Address { get; set; } = "";
    public int TimeoutMs { get; set; } = 2000;
}
