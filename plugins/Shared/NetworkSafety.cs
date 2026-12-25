using System.Net;
using System.Net.Sockets;

namespace Paddock.Widgets;

/// <summary>Rules for sending credentials (tokens, API secrets) to servers the user configured.</summary>
internal static class NetworkSafety
{
    /// <summary>
    /// Credentials may only travel encrypted (https/wss) – or unencrypted (http/ws) inside the home network
    /// (localhost, private IP ranges, local host names), where self-hosted services often run without TLS.
    /// </summary>
    public static bool MaySendCredentials(Uri site) =>
        site.Scheme == Uri.UriSchemeHttps || site.Scheme == Uri.UriSchemeWss
        || ((site.Scheme == Uri.UriSchemeHttp || site.Scheme == Uri.UriSchemeWs) && IsHomeNetwork(site));

    // Names that never resolve on the internet: mDNS, the reserved private-use TLDs, and the FRITZ!Box router domain.
    private static readonly string[] LocalSuffixes = [".local", ".lan", ".home.arpa", ".internal", ".home", ".fritz.box"];

    public static bool IsHomeNetwork(Uri site)
    {
        var host = site.IdnHost.Trim('[', ']');
        if (IPAddress.TryParse(host, out var ip))
        {
            if (IPAddress.IsLoopback(ip)) return true;
            if (ip.IsIPv4MappedToIPv6) ip = ip.MapToIPv4();
            if (ip.AddressFamily == AddressFamily.InterNetworkV6)
                return ip.IsIPv6LinkLocal || ip.IsIPv6UniqueLocal;
            var b = ip.GetAddressBytes();
            return b[0] == 10 || (b[0] == 172 && b[1] is >= 16 and <= 31) || (b[0] == 192 && b[1] == 168) || (b[0] == 169 && b[1] == 254);
        }
        return host.Equals("localhost", StringComparison.OrdinalIgnoreCase)
               || !host.Contains('.') // single-label name in the LAN, e.g. "nas"
               || LocalSuffixes.Any(s => host.EndsWith(s, StringComparison.OrdinalIgnoreCase))
               || host.Equals("pi.hole", StringComparison.OrdinalIgnoreCase); // Pi-hole's own name, answered by itself
    }

    public enum CertCheck { FirstUse, Match, Mismatch }

    /// <summary>Compares the certificate a server presents with the pinned fingerprint (hex, any case/separators).</summary>
    public static CertCheck CheckCertificate(string? pinned, string presented)
    {
        var p = NormalizeFingerprint(pinned);
        if (p.Length == 0) return CertCheck.FirstUse;
        return p == NormalizeFingerprint(presented) ? CertCheck.Match : CertCheck.Mismatch;
    }

    public static string NormalizeFingerprint(string? value) =>
        new string((value ?? "").Where(Uri.IsHexDigit).Select(char.ToUpperInvariant).ToArray());
}
