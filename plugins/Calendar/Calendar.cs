using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Paddock.Widgets;

public sealed class CalendarConfig
{
    /// <summary>ICS URLs (Outlook "publish calendar", Google "secret address in iCal format") or file paths.</summary>
    public List<string> Feeds { get; set; } = [];
    public int Days { get; set; } = 3;
    public int Max { get; set; } = 8;
    public int IntervalMinutes { get; set; } = 15;
}

public sealed record CalendarEvent(DateTimeOffset Start, DateTimeOffset End, bool AllDay, string Title, string? Location, string? JoinUrl);

/// <summary>
/// Reads iCalendar (RFC 5545) feeds: VEVENT with time zones, all-day events, RRULE (DAILY/WEEKLY/MONTHLY/YEARLY with
/// INTERVAL, COUNT, UNTIL, BYDAY, BYMONTHDAY), EXDATE, RECURRENCE-ID overrides and cancelled events.
/// </summary>
public static partial class Ics
{
    private sealed class Prop(string name, Dictionary<string, string> parameters, string value)
    {
        public string Name { get; } = name;
        public Dictionary<string, string> Params { get; } = parameters;
        public string Value { get; } = value;
    }

    private sealed class RawEvent
    {
        public List<Prop> Props { get; } = [];
        public Prop? Get(string name) => Props.FirstOrDefault(p => p.Name == name);
        public IEnumerable<Prop> All(string name) => Props.Where(p => p.Name == name);
    }

    /// <summary>Occurrences overlapping [from, to), sorted by start.</summary>
    public static List<CalendarEvent> Occurrences(string ics, DateTimeOffset from, DateTimeOffset to)
    {
        var events = ParseEvents(ics);
        // Single-instance changes of a series (RECURRENCE-ID) replace the generated occurrence.
        var overrides = events.Where(e => e.Get("RECURRENCE-ID") is not null)
            .Select(e => (Uid: e.Get("UID")?.Value ?? "", Original: ParseDate(e.Get("RECURRENCE-ID")!).Start))
            .ToHashSet();

        var result = new List<CalendarEvent>();
        foreach (var e in events)
        {
            if (e.Get("DTSTART") is not { } dtStart) continue;
            var (start, allDay) = ParseDate(dtStart);
            var end = e.Get("DTEND") is { } dtEnd ? ParseDate(dtEnd).Start
                : e.Get("DURATION") is { } dur ? start + ParseDuration(dur.Value)
                : allDay ? start.AddDays(1) : start;
            var length = end - start;
            var cancelled = e.Get("STATUS")?.Value.Equals("CANCELLED", StringComparison.OrdinalIgnoreCase) == true;
            var title = Unescape(e.Get("SUMMARY")?.Value ?? L.T("(ohne Titel)", "(no title)"));
            var location = e.Get("LOCATION") is { } loc ? Unescape(loc.Value) : null;
            var join = FindJoinUrl(string.Join("\n", e.Props.Where(p => p.Name is "LOCATION" or "DESCRIPTION" or "URL" or "X-MICROSOFT-SKYPETEAMSMEETINGURL" or "X-GOOGLE-CONFERENCE").Select(p => Unescape(p.Value))));
            var uid = e.Get("UID")?.Value ?? "";
            var isOverride = e.Get("RECURRENCE-ID") is not null;

            IEnumerable<DateTimeOffset> starts = e.Get("RRULE") is { } rrule && !isOverride
                ? Expand(start, rrule.Value, to, ExDates(e))
                : [start];
            foreach (var s in starts)
            {
                if (cancelled) break;
                if (!isOverride && overrides.Contains((uid, s))) continue;
                var occurrenceEnd = s + length;
                if (occurrenceEnd <= from && length > TimeSpan.Zero || s >= to || (length == TimeSpan.Zero && s < from)) continue;
                result.Add(new CalendarEvent(s, occurrenceEnd, allDay, title, location, join));
            }
        }
        return [.. result.OrderBy(r => r.Start).ThenBy(r => r.Title, StringComparer.CurrentCultureIgnoreCase)];
    }

    private static List<RawEvent> ParseEvents(string ics)
    {
        var events = new List<RawEvent>();
        RawEvent? current = null;
        var depth = 0; // ignore VALARM etc. nested in VEVENT
        foreach (var line in Unfold(ics))
        {
            if (line.Equals("BEGIN:VEVENT", StringComparison.OrdinalIgnoreCase)) { current = new RawEvent(); depth = 0; continue; }
            if (line.Equals("END:VEVENT", StringComparison.OrdinalIgnoreCase)) { if (current is not null) events.Add(current); current = null; continue; }
            if (current is null) continue;
            if (line.StartsWith("BEGIN:", StringComparison.OrdinalIgnoreCase)) { depth++; continue; }
            if (line.StartsWith("END:", StringComparison.OrdinalIgnoreCase)) { depth--; continue; }
            if (depth > 0 || ParseLine(line) is not { } prop) continue;
            current.Props.Add(prop);
        }
        return events;
    }

    /// <summary>Joins folded lines (continuations start with a space or tab).</summary>
    private static IEnumerable<string> Unfold(string ics)
    {
        var sb = new StringBuilder();
        foreach (var raw in ics.Replace("\r\n", "\n").Split('\n'))
        {
            if (raw.Length > 0 && raw[0] is ' ' or '\t') { sb.Append(raw, 1, raw.Length - 1); continue; }
            if (sb.Length > 0) yield return sb.ToString();
            sb.Clear().Append(raw.TrimEnd('\r'));
        }
        if (sb.Length > 0) yield return sb.ToString();
    }

    private static Prop? ParseLine(string line)
    {
        // NAME;PARAM=a;PARAM2="b:c":VALUE – colons inside quoted parameter values don't end the name part.
        var inQuotes = false;
        var colon = -1;
        for (var i = 0; i < line.Length; i++)
        {
            if (line[i] == '"') inQuotes = !inQuotes;
            else if (line[i] == ':' && !inQuotes) { colon = i; break; }
        }
        if (colon <= 0) return null;
        var head = line[..colon].Split(';');
        var parameters = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var p in head.Skip(1))
        {
            var eq = p.IndexOf('=');
            if (eq > 0) parameters[p[..eq]] = p[(eq + 1)..].Trim('"');
        }
        return new Prop(head[0].ToUpperInvariant(), parameters, line[(colon + 1)..]);
    }

    private static (DateTimeOffset Start, bool AllDay) ParseDate(Prop prop) => ParseDateValue(prop.Value, prop.Params);

    private static (DateTimeOffset Start, bool AllDay) ParseDateValue(string value, Dictionary<string, string> parameters)
    {
        value = value.Trim();
        if (value.Length == 8 || parameters.TryGetValue("VALUE", out var v) && v.Equals("DATE", StringComparison.OrdinalIgnoreCase))
        {
            var d = DateTime.ParseExact(value[..8], "yyyyMMdd", CultureInfo.InvariantCulture);
            return (new DateTimeOffset(d, TimeZoneInfo.Local.GetUtcOffset(d)), true);
        }
        var utc = value.EndsWith('Z');
        var local = DateTime.ParseExact(value.TrimEnd('Z')[..15], "yyyyMMdd'T'HHmmss", CultureInfo.InvariantCulture);
        if (utc) return (new DateTimeOffset(local, TimeSpan.Zero).ToLocalTime(), false);
        var zone = parameters.TryGetValue("TZID", out var tzid) ? FindZone(tzid) : TimeZoneInfo.Local;
        return (new DateTimeOffset(local, zone.GetUtcOffset(local)).ToLocalTime(), false);
    }

    /// <summary>Windows ids ("W. Europe Standard Time"), IANA ids ("Europe/Berlin") and Outlook's quoted variants.</summary>
    private static TimeZoneInfo FindZone(string tzid)
    {
        var id = tzid.Trim('"', '/');
        try { return TimeZoneInfo.FindSystemTimeZoneById(id); }
        catch (Exception ex) when (ex is TimeZoneNotFoundException or InvalidTimeZoneException)
        {
            if (TimeZoneInfo.TryConvertIanaIdToWindowsId(id, out var windowsId))
                try { return TimeZoneInfo.FindSystemTimeZoneById(windowsId); } catch (TimeZoneNotFoundException) { }
            return TimeZoneInfo.Local;
        }
    }

    private static TimeSpan ParseDuration(string value)
    {
        var m = DurationRegex().Match(value);
        if (!m.Success) return TimeSpan.Zero;
        double G(string g) => m.Groups[g].Success ? double.Parse(m.Groups[g].Value, CultureInfo.InvariantCulture) : 0;
        var span = TimeSpan.FromDays(G("w") * 7 + G("d")) + TimeSpan.FromHours(G("h")) + TimeSpan.FromMinutes(G("m")) + TimeSpan.FromSeconds(G("s"));
        return m.Groups["neg"].Success ? -span : span;
    }

    [GeneratedRegex(@"^(?<neg>-)?P(?:(?<w>\d+)W)?(?:(?<d>\d+)D)?(?:T(?:(?<h>\d+)H)?(?:(?<m>\d+)M)?(?:(?<s>\d+)S)?)?$", RegexOptions.IgnoreCase)]
    private static partial Regex DurationRegex();

    private static HashSet<DateTimeOffset> ExDates(RawEvent e)
    {
        var set = new HashSet<DateTimeOffset>();
        foreach (var ex in e.All("EXDATE"))
            foreach (var v in ex.Value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                set.Add(ParseDateValue(v, ex.Params).Start);
        return set;
    }

    private static readonly Dictionary<string, DayOfWeek> Days = new()
    {
        ["MO"] = DayOfWeek.Monday, ["TU"] = DayOfWeek.Tuesday, ["WE"] = DayOfWeek.Wednesday, ["TH"] = DayOfWeek.Thursday,
        ["FR"] = DayOfWeek.Friday, ["SA"] = DayOfWeek.Saturday, ["SU"] = DayOfWeek.Sunday,
    };

    private static IEnumerable<DateTimeOffset> Expand(DateTimeOffset start, string rrule, DateTimeOffset until, HashSet<DateTimeOffset> exDates)
    {
        var parts = rrule.Split(';', StringSplitOptions.RemoveEmptyEntries)
            .Select(p => p.Split('=', 2)).Where(p => p.Length == 2)
            .ToDictionary(p => p[0].ToUpperInvariant(), p => p[1], StringComparer.OrdinalIgnoreCase);
        var freq = parts.GetValueOrDefault("FREQ", "").ToUpperInvariant();
        var interval = int.TryParse(parts.GetValueOrDefault("INTERVAL"), out var iv) && iv > 0 ? iv : 1;
        int? count = int.TryParse(parts.GetValueOrDefault("COUNT"), out var c) ? c : null;
        var limit = until;
        if (parts.TryGetValue("UNTIL", out var u))
        {
            var untilDate = ParseDateValue(u, []).Start;
            if (u.Trim().Length == 8) untilDate = untilDate.AddDays(1).AddTicks(-1); // whole day inclusive
            if (untilDate < limit) limit = untilDate;
        }
        var byDay = parts.TryGetValue("BYDAY", out var bd) ? bd.Split(',', StringSplitOptions.RemoveEmptyEntries) : [];
        var byMonthDay = parts.TryGetValue("BYMONTHDAY", out var bmd)
            ? bmd.Split(',').Select(x => int.TryParse(x, out var n) ? n : 0).Where(n => n != 0).ToArray() : [];

        // Wall-clock time of the series stays the same across DST changes.
        var zoneTime = start.LocalDateTime;
        var produced = 0;
        for (var period = 0; period < 5000; period++)
        {
            var candidates = new List<DateTime>();
            switch (freq)
            {
                case "DAILY":
                    candidates.Add(zoneTime.AddDays(period * interval));
                    break;
                case "WEEKLY":
                    var weekStart = zoneTime.Date.AddDays(-(((int)zoneTime.DayOfWeek + 6) % 7)).AddDays(7 * period * interval);
                    if (byDay.Length == 0) candidates.Add(zoneTime.AddDays(7 * period * interval));
                    else
                        foreach (var d in byDay)
                            if (Days.TryGetValue(d.Trim()[^2..].ToUpperInvariant(), out var dow))
                                candidates.Add(weekStart.AddDays(((int)dow + 6) % 7) + zoneTime.TimeOfDay);
                    break;
                case "MONTHLY":
                    var month = new DateTime(zoneTime.Year, zoneTime.Month, 1).AddMonths(period * interval);
                    if (byMonthDay.Length > 0)
                        foreach (var md in byMonthDay)
                        {
                            var dim = DateTime.DaysInMonth(month.Year, month.Month);
                            var day = md > 0 ? md : dim + md + 1;
                            if (day >= 1 && day <= dim) candidates.Add(month.AddDays(day - 1) + zoneTime.TimeOfDay);
                        }
                    else if (byDay.Length > 0)
                        foreach (var d in byDay) { if (NthWeekday(month, d) is { } nth) candidates.Add(nth + zoneTime.TimeOfDay); }
                    else if (zoneTime.Day <= DateTime.DaysInMonth(month.Year, month.Month))
                        candidates.Add(month.AddDays(zoneTime.Day - 1) + zoneTime.TimeOfDay);
                    break;
                case "YEARLY":
                    var year = zoneTime.Year + period * interval;
                    if (zoneTime.Month != 2 || zoneTime.Day != 29 || DateTime.IsLeapYear(year))
                        candidates.Add(new DateTime(year, zoneTime.Month, zoneTime.Day) + zoneTime.TimeOfDay);
                    break;
                default:
                    yield return start;
                    yield break;
            }

            foreach (var local in candidates.OrderBy(x => x))
            {
                if (local < zoneTime) continue; // before DTSTART within the first period
                var occurrence = new DateTimeOffset(local, TimeZoneInfo.Local.GetUtcOffset(local));
                if (occurrence > limit) yield break;
                produced++;
                if (count is { } max && produced > max) yield break;
                if (!exDates.Contains(occurrence)) yield return occurrence;
            }
        }
    }

    /// <summary>"2MO" = second Monday, "-1FR" = last Friday, "MO" = first Monday (Paddock simplification).</summary>
    private static DateTime? NthWeekday(DateTime month, string spec)
    {
        spec = spec.Trim().ToUpperInvariant();
        if (spec.Length < 2 || !Days.TryGetValue(spec[^2..], out var dow)) return null;
        var n = spec.Length > 2 && int.TryParse(spec[..^2], out var parsed) ? parsed : 1;
        var dim = DateTime.DaysInMonth(month.Year, month.Month);
        if (n > 0)
        {
            var first = month.AddDays(((int)dow - (int)month.DayOfWeek + 7) % 7);
            var day = first.AddDays(7 * (n - 1));
            return day.Month == month.Month ? day : null;
        }
        var last = month.AddDays(dim - 1);
        var lastDow = last.AddDays(-(((int)last.DayOfWeek - (int)dow + 7) % 7));
        var result = lastDow.AddDays(7 * (n + 1));
        return result.Month == month.Month ? result : null;
    }

    public static string Unescape(string text) =>
        text.Replace("\\n", "\n").Replace("\\N", "\n").Replace("\\,", ",").Replace("\\;", ";").Replace("\\\\", "\\").Trim();

    [GeneratedRegex(@"https://(?:teams\.microsoft\.com/l/meetup-join/|teams\.live\.com/meet/|[\w.-]*zoom\.us/(?:j|my)/|meet\.google\.com/|[\w.-]*webex\.com/(?:meet|join|[\w.-]+/j\.php))[^\s""<>]+", RegexOptions.IgnoreCase)]
    private static partial Regex JoinRegex();

    public static string? FindJoinUrl(string text) => JoinRegex().Match(text) is { Success: true } m ? m.Value.TrimEnd('>', ')', '.', ',') : null;
}
