using System.Windows;
using Paddock.App.Infrastructure;
using Paddock.Core.Rules;

namespace Paddock.App.Rules;

public sealed class MoveRow : Observable
{
    private bool _selected = true;
    public required RuleMatch Match { get; init; }
    public string RuleName => Match.Rule.Name;
    public string Source => Match.Item.Path;
    public string Destination => Match.Destination ?? "";
    public bool Selected { get => _selected; set => Set(ref _selected, value); }
}

public sealed record RuleSummaryRow(string Name, string Summary);

public partial class RulePreviewWindow : Window
{
    private readonly Func<IReadOnlyList<RuleMatch>, Task<(int Ok, int Failed)>> _execute;
    private readonly Func<(IReadOnlyList<RuleSummaryRow> Summary, IReadOnlyList<RuleMatch> Moves)> _compute;

    public RulePreviewWindow(
        Func<(IReadOnlyList<RuleSummaryRow>, IReadOnlyList<RuleMatch>)> compute,
        Func<IReadOnlyList<RuleMatch>, Task<(int, int)>> execute,
        Action openConfig)
    {
        InitializeComponent();
        _compute = compute;
        _execute = execute;
        OpenConfig.Click += (_, _) => openConfig();
        Apply.Click += (_, _) => RunSelected();
        Refresh();
    }

    private void Refresh()
    {
        var (summary, moves) = _compute();
        RuleSummary.ItemsSource = summary;
        Moves.ItemsSource = moves.Select(m => new MoveRow { Match = m }).ToList();
        Apply.IsEnabled = moves.Count > 0;
        Status.Text = moves.Count == 0 ? L.T("Keine Aufräumregel würde gerade etwas verschieben.", "No cleanup rule would move anything right now.") : L.T($"{moves.Count} Verschiebung(en) möglich", $"{moves.Count} move(s) possible");
    }

    private async void RunSelected()
    {
        var chosen = ((IEnumerable<MoveRow>)Moves.ItemsSource).Where(r => r.Selected).Select(r => r.Match).ToList();
        if (chosen.Count == 0) return;
        var answer = MessageBox.Show(this, L.T($"{chosen.Count} Element(e) jetzt verschieben?", $"Move {chosen.Count} item(s) now?"), Title, MessageBoxButton.OKCancel, MessageBoxImage.Question);
        if (answer != MessageBoxResult.OK) return;
        Apply.IsEnabled = false;
        Status.Text = L.T($"Verschiebe {chosen.Count} Element(e) …", $"Moving {chosen.Count} item(s) …");
        var (ok, failed) = await _execute(chosen);
        Refresh();
        Status.Text = failed == 0 ? L.T($"{ok} verschoben.", $"{ok} moved.") : L.T($"{ok} verschoben, {failed} fehlgeschlagen (siehe paddock.log).", $"{ok} moved, {failed} failed (see paddock.log).");
    }
}
