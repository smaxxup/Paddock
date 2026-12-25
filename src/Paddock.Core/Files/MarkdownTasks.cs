using System.Text.RegularExpressions;

namespace Paddock.Core.Files;

public sealed class TasksConfig
{
    public string File { get; set; } = L.T("{Documents}\\Paddock-Aufgaben.md", "{Documents}\\Paddock-Tasks.md");
    public bool HideDone { get; set; }
}

public sealed record TaskItem(int Line, bool Done, string Text);

/// <summary>Markdown checklist ("- [ ] text" / "- [x] text"); everything else in the file is kept as it is.</summary>
public static partial class MarkdownTasks
{
    [GeneratedRegex(@"^(\s*[-*+]\s+)\[([ xX])\]\s?(.*)$")]
    private static partial Regex TaskRegex();

    public static List<TaskItem> Parse(string text)
    {
        var lines = SplitLines(text);
        var items = new List<TaskItem>();
        for (var i = 0; i < lines.Length; i++)
            if (TaskRegex().Match(lines[i]) is { Success: true } m)
                items.Add(new TaskItem(i, m.Groups[2].Value is "x" or "X", m.Groups[3].Value.Trim()));
        return items;
    }

    public static string Toggle(string text, int line)
    {
        var lines = SplitLines(text);
        if (line < 0 || line >= lines.Length || TaskRegex().Match(lines[line]) is not { Success: true } m) return text;
        var done = m.Groups[2].Value is "x" or "X";
        lines[line] = $"{m.Groups[1].Value}[{(done ? " " : "x")}] {m.Groups[3].Value}".TrimEnd();
        return string.Join(Newline(text), lines);
    }

    public static string Add(string text, string task)
    {
        task = task.Replace('\r', ' ').Replace('\n', ' ').Trim();
        if (task.Length == 0) return text;
        var nl = Newline(text);
        var body = text.Length == 0 || text.EndsWith('\n') ? text : text + nl;
        return body + "- [ ] " + task + nl;
    }

    /// <summary>Removes checked items (the "clean up" action).</summary>
    public static string RemoveDone(string text)
    {
        var lines = SplitLines(text);
        return string.Join(Newline(text), lines.Where(l => TaskRegex().Match(l) is not { Success: true } m || m.Groups[2].Value == " "));
    }

    private static string[] SplitLines(string text) => text.Replace("\r\n", "\n").Split('\n');
    private static string Newline(string text) => text.Contains("\r\n") ? "\r\n" : "\n";
}
