namespace Paddock.Widgets;

public sealed class MediaConfig
{
    public bool ShowCover { get; set; } = true;
    public bool ShowProgress { get; set; } = true;
}

/// <summary>A copy of what one player reports; nothing in it calls Windows any more.</summary>
/// <param name="Position">Playing position at <paramref name="MeasuredAt"/>; players report it only now and then.</param>
public sealed record MediaState(
    string AppId, string Title, string Artist, bool Playing,
    bool CanPrevious, bool CanToggle, bool CanNext,
    TimeSpan Position, TimeSpan Duration, DateTimeOffset MeasuredAt, double Rate = 1)
{
    /// <summary>Longer "tracks" are live streams, for which browsers report nonsense.</summary>
    private static readonly TimeSpan Longest = TimeSpan.FromDays(1);

    public bool HasProgress => Duration > TimeSpan.Zero && Duration < Longest;

    public TimeSpan PositionAt(DateTimeOffset now)
    {
        var position = Playing && now > MeasuredAt ? Position + (now - MeasuredAt) * Rate : Position;
        return position < TimeSpan.Zero ? TimeSpan.Zero : position > Duration ? Duration : position;
    }

    public double ShareAt(DateTimeOffset now) => HasProgress ? PositionAt(now) / Duration : 0;
}

public static class MediaText
{
    private static readonly Dictionary<string, string> KnownApps = new(StringComparer.OrdinalIgnoreCase)
    {
        ["308046B0AF4A39CB"] = "Firefox", // the id Firefox registers under
        ["MSEdge"] = "Microsoft Edge",
        ["Chrome"] = "Google Chrome",
        ["vlc"] = "VLC",
        ["Microsoft.ZuneMusic"] = L.T("Medienwiedergabe", "Media Player"),
        ["Microsoft.ZuneVideo"] = L.T("Filme & TV", "Movies & TV"),
        ["SpotifyMusic"] = "Spotify",
    };

    /// <summary>"Spotify.exe", "SpotifyAB.SpotifyMusic_zpdnekdrzrea0!Spotify" and the like as a name for people.</summary>
    public static string AppName(string appId)
    {
        var bang = appId.IndexOf('!');
        if (bang > 0) // store app: Publisher.Name_hash!App
        {
            var package = appId[..bang].Split('_')[0];
            if (KnownApps.TryGetValue(package, out var store)) return store;
            var name = package[(package.LastIndexOf('.') + 1)..];
            return KnownApps.GetValueOrDefault(name, name);
        }
        var file = appId[(appId.LastIndexOfAny(['\\', '/']) + 1)..];
        if (file.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) file = file[..^4];
        return KnownApps.GetValueOrDefault(file.Split('.')[0], file); // "Chrome.UserData.Profile1", "MSEdge.Profile2"
    }

    public static string Time(TimeSpan t) => t.TotalHours >= 1 ? $"{(int)t.TotalHours}:{t:mm\\:ss}" : $"{(int)t.TotalMinutes}:{t:ss}";

    /// <summary>The next player in the list, for the switch; the first one if the current one is gone.</summary>
    public static string? Next(IReadOnlyList<string> apps, string? current) =>
        apps.Count == 0 ? null : apps[(apps.ToList().IndexOf(current ?? "") + 1) % apps.Count];
}
