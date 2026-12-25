using System.Globalization;
using Paddock.Core.Model;

namespace Paddock.Core.Profiles;

/// <summary>
/// Decides which profile is in effect. Priority: gaming profile (while a fullscreen game runs)
/// &gt; profile picked by hand &gt; first profile whose schedule matches &gt; none (all paddocks visible).
/// </summary>
public static class ProfileSelector
{
    public static ProfileConfig? Effective(AppConfig config, DateTime nowLocal, bool gaming)
    {
        if (gaming && config.Profiles.FirstOrDefault(p => p.WhenGaming) is { } gameProfile) return gameProfile;
        if (config.ActiveProfile is { } name && Find(config, name) is { } manual) return manual;
        return config.Profiles.FirstOrDefault(p => p.Schedule is { } s && IsActive(s, nowLocal));
    }

    public static ProfileConfig? Find(AppConfig config, string name) =>
        config.Profiles.FirstOrDefault(p => p.Name.Equals(name, StringComparison.OrdinalIgnoreCase));

    public static bool IsVisible(ProfileConfig? profile, string paddockId) =>
        profile is null || profile.Paddocks.Count == 0 || profile.Paddocks.Contains(paddockId);

    /// <summary>True if <paramref name="now"/> falls on one of the days and inside the time window (which may cross midnight).</summary>
    public static bool IsActive(ProfileSchedule schedule, DateTime now)
    {
        if (!TryTime(schedule.From, out var from) || !TryTime(schedule.To, out var to)) return false;
        var days = ParseDays(schedule.Days);
        var t = now.TimeOfDay;
        if (from <= to) return days.Contains(now.DayOfWeek) && t >= from && t < to;
        // Overnight window, e.g. 22:00–06:00: the evening part belongs to the start day, the morning part to the day before.
        return (days.Contains(now.DayOfWeek) && t >= from) || (days.Contains(now.AddDays(-1).DayOfWeek) && t < to);
    }

    private static bool TryTime(string text, out TimeSpan value) =>
        TimeSpan.TryParseExact(text.Trim(), [@"h\:mm", @"hh\:mm"], CultureInfo.InvariantCulture, out value);

    private static readonly Dictionary<string, DayOfWeek> DayNames = new(StringComparer.OrdinalIgnoreCase)
    {
        ["mo"] = DayOfWeek.Monday, ["di"] = DayOfWeek.Tuesday, ["mi"] = DayOfWeek.Wednesday, ["do"] = DayOfWeek.Thursday,
        ["fr"] = DayOfWeek.Friday, ["sa"] = DayOfWeek.Saturday, ["so"] = DayOfWeek.Sunday,
        ["mon"] = DayOfWeek.Monday, ["tue"] = DayOfWeek.Tuesday, ["wed"] = DayOfWeek.Wednesday, ["thu"] = DayOfWeek.Thursday,
        ["fri"] = DayOfWeek.Friday, ["sat"] = DayOfWeek.Saturday, ["sun"] = DayOfWeek.Sunday,
    };

    /// <summary>"Mo-Fr", "Sa,So", "Mon-Fri,Sun", "täglich" / "*" / "" = every day. Ranges may wrap ("Fr-Mo").</summary>
    public static HashSet<DayOfWeek> ParseDays(string? text)
    {
        var all = Enum.GetValues<DayOfWeek>().ToHashSet();
        if (string.IsNullOrWhiteSpace(text) || text.Trim() is "*" or "täglich" or "taeglich" or "daily") return all;
        var result = new HashSet<DayOfWeek>();
        foreach (var part in text.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            var range = part.Split('-', StringSplitOptions.TrimEntries);
            if (range.Length == 1 && DayNames.TryGetValue(range[0], out var single)) result.Add(single);
            else if (range.Length == 2 && DayNames.TryGetValue(range[0], out var start) && DayNames.TryGetValue(range[1], out var end))
            {
                for (var d = start; ; d = (DayOfWeek)(((int)d + 1) % 7))
                {
                    result.Add(d);
                    if (d == end) break;
                }
            }
        }
        return result;
    }
}
