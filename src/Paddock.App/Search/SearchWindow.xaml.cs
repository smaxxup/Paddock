using System.Windows;
using System.Windows.Input;
using Paddock.App.Paddocks;
using Paddock.App.Interop;
using Paddock.Core.Search;

namespace Paddock.App.Search;

public sealed record SearchResult(ItemViewModel Item, string PaddockTitle);

/// <summary>Keyboard-driven quick search over everything shown in paddocks (global hotkey).</summary>
public partial class SearchWindow : Window
{
    private readonly Func<IEnumerable<SearchResult>> _source;
    private List<SearchResult> _all = [];

    public SearchWindow(Func<IEnumerable<SearchResult>> source)
    {
        InitializeComponent();
        _source = source;
        Query.TextChanged += (_, _) => Update();
        PreviewKeyDown += OnKey;
        Deactivated += (_, _) => Hide();
        Results.MouseDoubleClick += (_, _) => Launch(reveal: false);
    }

    /// <param name="remote">Called from the control pipe, not by a hotkey: needs help to come to the front.</param>
    public void Toggle(bool remote = false)
    {
        if (IsVisible) { Hide(); return; }
        _all = _source().ToList();
        Query.Text = "";
        Update();
        CenterOnCursorMonitor();
        Show();
        if (remote) Native.ForceForeground(new System.Windows.Interop.WindowInteropHelper(this).Handle);
        Activate();
        Query.Focus();
        Keyboard.Focus(Query);
    }

    private void CenterOnCursorMonitor()
    {
        Native.GetCursorPos(out var pt);
        var screen = System.Windows.Forms.Screen.FromPoint(new System.Drawing.Point(pt.X, pt.Y)).WorkingArea;
        var dpi = System.Windows.Media.VisualTreeHelper.GetDpi(this).DpiScaleX;
        Left = screen.Left / dpi + (screen.Width / dpi - Width) / 2;
        Top = screen.Top / dpi + screen.Height / dpi * 0.22;
    }

    private void Update()
    {
        Placeholder.Visibility = Query.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        var ranked = Query.Text.Trim().Length == 0
            ? _all.OrderBy(r => r.Item.Name, StringComparer.CurrentCultureIgnoreCase).Take(12)
            : FuzzyMatcher.Rank(_all, Query.Text, r => r.Item.Name, 40).Select(r => r.Item);
        Results.ItemsSource = ranked.ToList();
        if (Results.Items.Count > 0) Results.SelectedIndex = 0;
    }

    private void OnKey(object sender, KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Escape: Hide(); e.Handled = true; break;
            case Key.Down: Move(1); e.Handled = true; break;
            case Key.Up: Move(-1); e.Handled = true; break;
            case Key.Enter: Launch(reveal: Keyboard.Modifiers.HasFlag(ModifierKeys.Control)); e.Handled = true; break;
        }
    }

    private void Move(int delta)
    {
        if (Results.Items.Count == 0) return;
        Results.SelectedIndex = Math.Clamp(Results.SelectedIndex + delta, 0, Results.Items.Count - 1);
        Results.ScrollIntoView(Results.SelectedItem);
    }

    private void Launch(bool reveal)
    {
        if (Results.SelectedItem is not SearchResult r) return;
        Hide();
        if (reveal) Shell.RevealInExplorer(r.Item.Path);
        else Shell.Open(r.Item.Path);
    }
}
