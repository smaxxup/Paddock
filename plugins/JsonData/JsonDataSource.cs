using System.Net;
using System.Net.Http;
using System.Net.Security;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Paddock.Widgets;

/// <summary>A message meant for the user (no stack trace, never contains the secret).</summary>
internal sealed class DataSourceException(string message, bool certificateChanged = false) : Exception(message)
{
    /// <summary>The server presented a different certificate than the pinned one.</summary>
    public bool CertificateChanged { get; } = certificateChanged;
}

/// <summary>
/// Fetches the JSON of a data widget. Own HttpClient per widget, because of the per-server certificate pin;
/// redirects are not followed, so headers with API keys never reach another server.
/// </summary>
internal sealed class JsonDataSource : IDisposable
{
    private const int MaxResponseBytes = 4 * 1024 * 1024;
    private readonly DataWidgetConfig _config;
    private readonly HttpClient _http;
    private string _pin;
    private bool _mismatch;

    public JsonDataSource(DataWidgetConfig config)
    {
        _config = config;
        _pin = config.CertFingerprint;
        var handler = new SocketsHttpHandler
        {
            AllowAutoRedirect = false,
            UseCookies = false,
            ConnectTimeout = TimeSpan.FromSeconds(10),
            PooledConnectionLifetime = TimeSpan.FromMinutes(5),
        };
        if (config.AllowSelfSigned) handler.SslOptions.RemoteCertificateValidationCallback = Validate;
        _http = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
        _http.DefaultRequestHeaders.UserAgent.ParseAdd("Paddock-Data-Widget");
    }

    /// <summary>Fingerprint pinned during the last request (first contact with a self-signed server), else null.</summary>
    public string? NewPin { get; private set; }

    /// <summary>
    /// Self-signed certificates: no CA vouches for them, so the first one seen is pinned and later ones must match.
    /// Runs in the TLS handshake, before any header with credentials is sent.
    /// </summary>
    private bool Validate(object sender, X509Certificate? certificate, X509Chain? chain, SslPolicyErrors errors)
    {
        if (errors == SslPolicyErrors.None) return true;
        if (certificate is null || errors.HasFlag(SslPolicyErrors.RemoteCertificateNotAvailable)) return false;
        var presented = certificate.GetCertHashString(HashAlgorithmName.SHA256);
        switch (NetworkSafety.CheckCertificate(_pin, presented))
        {
            case NetworkSafety.CertCheck.FirstUse:
                _pin = presented;
                NewPin = presented;
                return true;
            case NetworkSafety.CertCheck.Match:
                return true;
            default:
                _mismatch = true;
                return false;
        }
    }

    public async Task<JsonNode?> FetchAsync(string? secret, CancellationToken ct)
    {
        var uri = DataWidget.RequestUri(_config, secret)
                  ?? throw new DataSourceException(L.T("Bitte eine gültige Adresse mit http:// oder https:// eintragen.", "Please enter a valid address starting with http:// or https://."));
        if (DataWidget.SendsCredentials(_config) && !NetworkSafety.MaySendCredentials(uri))
            throw new DataSourceException(L.T("Zugangsdaten werden nur über https:// gesendet (unverschlüsselt nur im Heimnetz). Bitte die Adresse mit https:// eintragen.",
                "Credentials are only sent over https:// (unencrypted only on your home network). Please enter the address with https://."));

        using var request = new HttpRequestMessage(HttpMethod.Get, uri);
        request.Headers.Accept.ParseAdd("application/json");
        foreach (var (name, value) in DataWidget.RequestHeaders(_config, secret))
            if (!request.Headers.TryAddWithoutValidation(name, value))
                throw new DataSourceException(L.T($"Header „{name}“ ist ungültig.", $"Header “{name}” is invalid."));

        NewPin = null;
        _mismatch = false;
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(20)); // whole request including the body
        HttpResponseMessage response;
        try
        {
            response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
        }
        catch (HttpRequestException) when (_mismatch)
        {
            throw new DataSourceException(
                L.T(
                    "Der Server meldet sich mit einem anderen Zertifikat als bisher – Abruf abgelehnt, Zugangsdaten wurden nicht gesendet. " +
                    "Wurde das Zertifikat erneuert, im Widget-Dialog „Abrufen“ klicken und das neue bestätigen; sonst gibt sich womöglich ein anderes Gerät als dein Server aus.",
                    "The server presents a different certificate than before – request refused, no credentials were sent. " +
                    "If the certificate was renewed, click “Fetch” in the widget dialog and confirm the new one; otherwise another device may be posing as your server."),
                certificateChanged: true);
        }
        catch (HttpRequestException ex) when (ex.HttpRequestError == HttpRequestError.SecureConnectionError && !_config.AllowSelfSigned)
        {
            throw new DataSourceException(L.T("Das HTTPS-Zertifikat ist nicht vertrauenswürdig (selbstsigniert?). Im Widget-Dialog „Selbstsigniertes Zertifikat erlauben“ anhaken.",
                "The HTTPS certificate is not trusted (self-signed?). Tick “Allow self-signed HTTPS certificate” in the widget dialog."));
        }
        catch (HttpRequestException ex)
        {
            throw new DataSourceException(L.T($"Nicht erreichbar: {(ex.InnerException ?? ex).Message}", $"Not reachable: {(ex.InnerException ?? ex).Message}"));
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new DataSourceException(L.T("Zeitüberschreitung beim Abrufen.", "Timeout while fetching."));
        }

        using (response)
        {
            var status = (int)response.StatusCode;
            if (status is >= 300 and < 400)
            {
                var target = response.Headers.Location is { } location ? new Uri(uri, location).GetLeftPart(UriPartial.Path) : "?";
                throw new DataSourceException(L.T($"Der Server leitet weiter auf {target} – bitte diese Adresse direkt eintragen.",
                    $"The server redirects to {target} – please enter that address directly."));
            }
            if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
                throw new DataSourceException(L.T($"Zugriff verweigert ({status}) – Geheimnis und Header prüfen.", $"Access denied ({status}) – check secret and headers."));
            if (!response.IsSuccessStatusCode)
                throw new DataSourceException(L.T($"Der Server antwortet mit {status} {response.ReasonPhrase}.", $"The server answers with {status} {response.ReasonPhrase}."));
            var body = await ReadLimitedAsync(response.Content, timeout.Token, ct);
            try { return JsonNode.Parse(body); }
            catch (JsonException) { throw new DataSourceException(L.T("Die Antwort ist kein JSON.", "The answer is not JSON.")); }
        }
    }

    private static async Task<byte[]> ReadLimitedAsync(HttpContent content, CancellationToken token, CancellationToken userToken)
    {
        var tooLarge = new DataSourceException(L.T($"Die Antwort ist größer als {MaxResponseBytes / 1024 / 1024} MB.",
            $"The answer is larger than {MaxResponseBytes / 1024 / 1024} MB."));
        if (content.Headers.ContentLength > MaxResponseBytes) throw tooLarge;
        try
        {
            await using var stream = await content.ReadAsStreamAsync(token);
            using var buffer = new MemoryStream();
            var chunk = new byte[81920];
            int read;
            while ((read = await stream.ReadAsync(chunk, token)) > 0)
            {
                buffer.Write(chunk, 0, read);
                if (buffer.Length > MaxResponseBytes) throw tooLarge;
            }
            return buffer.ToArray();
        }
        catch (OperationCanceledException) when (!userToken.IsCancellationRequested)
        {
            throw new DataSourceException(L.T("Zeitüberschreitung beim Abrufen.", "Timeout while fetching."));
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException)
        {
            throw new DataSourceException(L.T($"Verbindung abgebrochen: {ex.Message}", $"Connection aborted: {ex.Message}"));
        }
    }

    public void Dispose() => _http.Dispose();
}
