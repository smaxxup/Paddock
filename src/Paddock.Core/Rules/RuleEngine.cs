using System.Globalization;
using System.Text.RegularExpressions;
using Paddock.Core.Model;

namespace Paddock.Core.Rules;

public sealed record RuleMatch(RuleConfig Rule, DesktopItem Item, string? Destination);

/// <summary>Evaluates rule conditions against item facts. Pure and side-effect free.</summary>
public static class RuleEngine
{
    private static readonly TimeSpan RegexTimeout = TimeSpan.FromMilliseconds(100);

    public static bool Matches(RuleConfig rule, DesktopItem item, DateTime nowUtc)
    {
        if (!rule.Enabled || rule.Conditions.Count == 0) return false;
        return rule.Match == MatchMode.All
            ? rule.Conditions.All(c => Evaluate(c, item, nowUtc))
            : rule.Conditions.Any(c => Evaluate(c, item, nowUtc));
    }

    /// <summary>First matching AssignToPaddock rule wins (rules are ordered by priority).</summary>
    public static RuleConfig? FirstAssignRule(IEnumerable<RuleConfig> rules, DesktopItem item, DateTime nowUtc) =>
        rules.FirstOrDefault(r => r.Action == RuleAction.AssignToPaddock && r.TargetPaddockId is not null && Matches(r, item, nowUtc));

    /// <summary>Computes what MoveToFolder rules would do with the given items, without doing it.</summary>
    public static List<RuleMatch> PreviewMoves(RuleConfig rule, IEnumerable<DesktopItem> items, DateTime nowUtc)
    {
        if (rule.Action != RuleAction.MoveToFolder || string.IsNullOrWhiteSpace(rule.TargetFolder)) return [];
        var result = new List<RuleMatch>();
        foreach (var item in items)
        {
            if (!Matches(rule, item, nowUtc)) continue;
            var folder = ExpandTargetFolder(rule.TargetFolder, item, nowUtc);
            // Never "move" an item into the folder it already lives in or into itself.
            var parent = Path.GetDirectoryName(item.Path) ?? "";
            if (DesktopItem.PathComparer.Equals(Path.TrimEndingDirectorySeparator(parent), Path.TrimEndingDirectorySeparator(folder))) continue;
            if (item.Kind == ItemKind.Folder && folder.StartsWith(item.Path + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) continue;
            result.Add(new RuleMatch(rule, item, Path.Combine(folder, item.FileName)));
        }
        return result;
    }

    /// <summary>Expands folder tokens, environment variables and {yyyy}/{MM}/{dd} (from the item's modification date).</summary>
    public static string ExpandTargetFolder(string template, DesktopItem item, DateTime nowUtc)
    {
        var date = item.ModifiedUtc == default ? nowUtc : item.ModifiedUtc;
        var local = date.ToLocalTime();
        var expanded = template
            .Replace("{yyyy}", local.ToString("yyyy", CultureInfo.InvariantCulture))
            .Replace("{MM}", local.ToString("MM", CultureInfo.InvariantCulture))
            .Replace("{dd}", local.ToString("dd", CultureInfo.InvariantCulture));
        return PathExpander.Expand(expanded);
    }

    public static bool Evaluate(RuleCondition c, DesktopItem item, DateTime nowUtc) => c.Field switch
    {
        ConditionField.Name => CompareText(item.DisplayName, c.Op, c.Value) || CompareText(item.FileName, c.Op, c.Value),
        ConditionField.Extension => CompareText(item.Extension, c.Op, NormalizeExtensions(c.Value)),
        ConditionField.Kind => CompareText(item.Kind.ToString(), c.Op, c.Value),
        ConditionField.AgeDays => CompareNumber((nowUtc - item.ModifiedUtc).TotalDays, c.Op, c.Value),
        ConditionField.SizeMB => item.Kind != ItemKind.Folder && CompareNumber(item.SizeBytes / 1024d / 1024d, c.Op, c.Value),
        _ => false,
    };

    private static string NormalizeExtensions(string value) =>
        string.Join(',', value.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .Select(e => e.StartsWith('.') ? e.ToLowerInvariant() : "." + e.ToLowerInvariant()));

    private static bool CompareText(string actual, ConditionOp op, string expected)
    {
        const StringComparison ci = StringComparison.OrdinalIgnoreCase;
        switch (op)
        {
            case ConditionOp.Contains: return actual.Contains(expected, ci);
            case ConditionOp.StartsWith: return actual.StartsWith(expected, ci);
            case ConditionOp.EndsWith: return actual.EndsWith(expected, ci);
            case ConditionOp.Equals: return actual.Equals(expected, ci);
            case ConditionOp.In:
                return expected.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
                    .Any(v => actual.Equals(v, ci));
            case ConditionOp.Regex:
                try { return Regex.IsMatch(actual, expected, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, RegexTimeout); }
                catch (ArgumentException) { return false; } // invalid pattern: the rule simply doesn't match
                catch (RegexMatchTimeoutException) { return false; }
            default: return false;
        }
    }

    private static bool CompareNumber(double actual, ConditionOp op, string expected)
    {
        if (!double.TryParse(expected, NumberStyles.Float, CultureInfo.InvariantCulture, out var value)) return false;
        return op switch
        {
            ConditionOp.GreaterThan => actual > value,
            ConditionOp.LessThan => actual < value,
            ConditionOp.Equals => Math.Abs(actual - value) < 0.0001,
            _ => false,
        };
    }
}
