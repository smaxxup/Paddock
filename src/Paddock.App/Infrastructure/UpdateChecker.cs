using System.Net;
using System.Net.Http;
using Paddock.Core.Updates;

namespace Paddock.App.Infrastructure;

/// <summary>Asks GitHub for the latest release. Sends nothing but the request itself (no ids, no statistics).</summary>
internal static class UpdateChecker
{
    private static readonly HttpClient Http = new(new SocketsHttpHandler { ConnectTimeout = TimeSpan.FromSeconds(10) })
    {
        Timeout = TimeSpan.FromSeconds(20),
        MaxResponseContentBufferSize = 1024 * 1024,
    };

    public static Version CurrentVersion => typeof(UpdateChecker).Assembly.GetName().Version ?? new Version(0, 0);

    /// <returns>The latest release (may be older or equal to this version), or an error text for the user.</returns>
    public static async Task<(ReleaseInfo? Release, string? Error)> CheckAsync()
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, UpdateCheck.LatestReleaseApi);
        request.Headers.Accept.ParseAdd("application/vnd.github+json");
        request.Headers.UserAgent.ParseAdd($"Paddock/{CurrentVersion.ToString(3)}");
        request.Headers.Add("X-GitHub-Api-Version", "2022-11-28");
        try
        {
            using var response = await Http.SendAsync(request);
            if (response.StatusCode == HttpStatusCode.NotFound)
                return (null, L.T("Keine Veröffentlichung gefunden – solange das Repository privat ist, kann Paddock nicht nachsehen.",
                    "No release found – as long as the repository is private, Paddock cannot look it up."));
            if (response.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.TooManyRequests)
                return (null, L.T("GitHub begrenzt gerade die Anfragen – später erneut versuchen.", "GitHub is limiting requests right now – please try again later."));
            if (!response.IsSuccessStatusCode)
                return (null, L.T($"GitHub antwortet mit {(int)response.StatusCode}.", $"GitHub answers with {(int)response.StatusCode}."));
            var release = UpdateCheck.Parse(await response.Content.ReadAsStringAsync());
            return release is null ? (null, L.T("Die Antwort von GitHub war unerwartet.", "Unexpected answer from GitHub.")) : (release, null);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            return (null, ex is TaskCanceledException ? L.T("Zeitüberschreitung – keine Verbindung zu GitHub.", "Timeout – no connection to GitHub.") : L.T($"Keine Verbindung zu GitHub: {(ex.InnerException ?? ex).Message}", $"No connection to GitHub: {(ex.InnerException ?? ex).Message}"));
        }
    }
}
