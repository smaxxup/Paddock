using System.Windows;
using System.Windows.Controls;
using Paddock.Core.Rules;

namespace Paddock.App.Dialogs;

/// <summary>Multiple choice of the file types that go into one paddock by themselves.</summary>
internal sealed class FileTypesWindow : Window
{
    private readonly HashSet<string> _selected;
    private readonly IReadOnlyDictionary<string, string> _takenBy;
    private readonly TextBox _other;

    /// <param name="selected">Types chosen so far.</param>
    /// <param name="takenBy">Types of other paddocks with the title of that paddock.</param>
    public FileTypesWindow(string paddockTitle, IEnumerable<string> selected, IReadOnlyDictionary<string, string> takenBy, bool hasOtherRules)
    {
        _selected = new(selected, StringComparer.OrdinalIgnoreCase);
        _takenBy = takenBy;

        Title = L.T($"Dateitypen – {paddockTitle}", $"File types – {paddockTitle}");
        Width = 520;
        Height = 620;
        MinWidth = 420;
        MinHeight = 360;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Topmost = true;

        var known = FileTypeRules.Groups.SelectMany(g => g.Types).ToHashSet(StringComparer.OrdinalIgnoreCase);
        _other = new TextBox { Text = string.Join(", ", _selected.Where(t => !known.Contains(t))), Margin = new Thickness(0, 4, 0, 0) };
        _selected.IntersectWith(known); // the text box owns the rest

        var list = new StackPanel();
        foreach (var group in FileTypeRules.Groups) list.Children.Add(group.Types.Length == 1 ? Single(group) : Multiple(group));

        var ok = new Button { Content = L.T("Übernehmen", "Apply"), IsDefault = true, MinWidth = 100, Margin = new Thickness(0, 0, 8, 0) };
        var cancel = new Button { Content = L.T("Abbrechen", "Cancel"), IsCancel = true, MinWidth = 90 };
        ok.Click += (_, _) => DialogResult = true;

        var top = new StackPanel
        {
            Margin = new Thickness(0, 0, 0, 10),
            Children =
            {
                new TextBlock { Text = L.T($"Was auf dem Desktop landet, kommt automatisch in „{paddockTitle}“:",
                    $"What lands on the desktop goes into “{paddockTitle}” automatically:"), TextWrapping = TextWrapping.Wrap },
            },
        };
        var bottom = new StackPanel
        {
            Margin = new Thickness(0, 10, 0, 0),
            Children =
            {
                new TextBlock { Text = L.T("Weitere Endungen (mit Komma getrennt, z. B. epub, dwg)", "More extensions (separated by commas, e.g. epub, dwg)") },
                _other,
                Hint(L.T(
                    "Gilt auch für Dateien, die schon auf dem Desktop liegen. Von Hand einsortierte bleiben, wo sie sind. " +
                    "Jeder Dateityp gehört zu einem Paddock: Hier Angehaktes wird dem bisherigen Paddock weggenommen.",
                    "Also applies to files that are already on the desktop. Items sorted by hand stay where they are. " +
                    "Each file type belongs to one paddock: what you tick here is taken away from its current paddock.")),
            },
        };
        if (hasOtherRules) bottom.Children.Add(Hint(L.T("Für dieses Paddock gibt es weitere Regeln in der Konfigurationsdatei. Sie bleiben unverändert.",
            "There are more rules for this paddock in the configuration file. They are left unchanged.")));
        bottom.Children.Add(new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 14, 0, 0),
            Children = { ok, cancel },
        });

        var root = new DockPanel { Margin = new Thickness(16) };
        DockPanel.SetDock(top, Dock.Top);
        DockPanel.SetDock(bottom, Dock.Bottom);
        root.Children.Add(top);
        root.Children.Add(bottom);
        root.Children.Add(new ScrollViewer { Content = list, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        Content = root;
    }

    public IReadOnlyCollection<string> Result => [.. _selected.Union(FileTypeRules.ParseExtensions(_other.Text), StringComparer.OrdinalIgnoreCase)];

    private FrameworkElement Single(FileTypeGroup group)
    {
        var type = group.Types[0];
        var box = new CheckBox { Content = Label(group.Name, group.Types), IsChecked = _selected.Contains(type) };
        box.Click += (_, _) => Set(type, box.IsChecked == true);
        return new Border { Child = box, Margin = new Thickness(25, 4, 0, 4) }; // in line with the boxes behind the arrows
    }

    private FrameworkElement Multiple(FileTypeGroup group)
    {
        var header = new CheckBox { Content = Label(group.Name, group.Types), VerticalAlignment = VerticalAlignment.Center };
        var boxes = group.Types.Select(type => (Type: type, Box: new CheckBox
        {
            Content = type[1..],
            MinWidth = 78,
            Margin = new Thickness(0, 3, 8, 3),
            ToolTip = _takenBy.TryGetValue(type, out var other) ? L.T($"Bisher in „{other}“", $"Currently in “{other}”") : null,
        })).ToList();

        void Refresh()
        {
            foreach (var (type, box) in boxes) box.IsChecked = _selected.Contains(type);
            var count = group.Types.Count(_selected.Contains);
            header.IsChecked = count == 0 ? false : count == group.Types.Length ? true : null; // null = some of them
        }

        foreach (var (type, box) in boxes) box.Click += (_, _) => { Set(type, box.IsChecked == true); Refresh(); };
        header.Click += (_, _) =>
        {
            var on = !group.Types.All(_selected.Contains); // "some" becomes "all"
            foreach (var type in group.Types) Set(type, on);
            Refresh();
        };
        Refresh();

        var wrap = new WrapPanel { Margin = new Thickness(44, 2, 0, 6) };
        foreach (var (_, box) in boxes) wrap.Children.Add(box);
        return new Expander { Header = header, Content = wrap, IsExpanded = header.IsChecked is null, Margin = new Thickness(0, 2, 0, 2) };
    }

    private TextBlock Label(string name, string[] types)
    {
        var text = new TextBlock { Text = name };
        var others = types.Select(t => _takenBy.GetValueOrDefault(t)).OfType<string>().Distinct().ToList();
        if (others.Count > 0)
            text.Inlines.Add(new System.Windows.Documents.Run(L.T($"   bisher{(types.Length > 1 ? " teilweise" : "")} in „{string.Join("“, „", others)}“",
                $"   currently{(types.Length > 1 ? " partly" : "")} in “{string.Join("”, “", others)}”")) { Foreground = SystemColors.GrayTextBrush });
        return text;
    }

    private void Set(string type, bool on)
    {
        if (on) _selected.Add(type);
        else _selected.Remove(type);
    }

    private static TextBlock Hint(string text) =>
        new() { Text = text, Opacity = 0.7, FontSize = 11, Margin = new Thickness(0, 6, 0, 0), TextWrapping = TextWrapping.Wrap };
}
