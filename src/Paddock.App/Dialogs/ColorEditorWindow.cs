using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Paddock.App.Infrastructure;
using Paddock.Core.Model;
using Paddock.Core.Theming;

namespace Paddock.App.Dialogs;

/// <summary>
/// Colour editor with live preview: per-paddock colours (with "same as global") or the global theme
/// (palette of the current mode, Windows accent, follow light/dark, corner radius). Cancel restores everything.
/// </summary>
internal sealed class ColorEditorWindow : Window
{
    private sealed record Row(string Label, Func<string?> Get, Action<string?> Set, string Fallback, bool WithAlpha, bool Optional);

    private readonly Action _preview;
    private readonly List<Action> _undo = [];
    private readonly StackPanel _rows = new();

    private ColorEditorWindow(string title, Action preview)
    {
        Title = title;
        _preview = preview;
        SizeToContent = SizeToContent.WidthAndHeight;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Topmost = true;

        var ok = new Button { Content = L.T("Übernehmen", "Apply"), IsDefault = true, MinWidth = 100, Margin = new Thickness(0, 0, 8, 0) };
        var cancel = new Button { Content = L.T("Abbrechen", "Cancel"), IsCancel = true, MinWidth = 90 };
        ok.Click += (_, _) => DialogResult = true;
        Closing += (_, _) =>
        {
            if (DialogResult == true) return;
            for (var i = _undo.Count - 1; i >= 0; i--) _undo[i]();
            _preview();
        };
        Content = new StackPanel
        {
            Margin = new Thickness(16),
            MinWidth = 420,
            Children =
            {
                _rows,
                new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 14, 0, 0), Children = { ok, cancel } },
            },
        };
    }

    /// <summary>Edits background, title bar and text colour of one paddock in place.</summary>
    public static bool EditPaddock(PaddockConfig paddock, ResolvedTheme global, Action preview)
    {
        var w = new ColorEditorWindow(L.T($"Farben – {paddock.Title}", $"Colors – {paddock.Title}"), preview);
        w.AddRow(new Row(L.T("Hintergrund", "Background"), () => paddock.Color, v => paddock.Color = v, global.Background, true, true));
        w.AddRow(new Row(L.T("Titelleiste", "Title bar"), () => paddock.TitleColor, v => paddock.TitleColor = v, global.TitleBackground, true, true));
        w.AddRow(new Row(L.T("Schrift", "Text"), () => paddock.TextColor, v => paddock.TextColor = v, global.Foreground, false, true));
        return w.ShowDialog() == true;
    }

    /// <summary>Edits the global theme in place; the palette of the currently active mode is shown.</summary>
    public static bool EditGlobal(ThemeConfig theme, bool darkActive, Action preview)
    {
        var w = new ColorEditorWindow(L.T("Darstellung", "Appearance"), preview);
        w.AddCheck(L.T("Windows-Akzentfarbe verwenden", "Use the Windows accent color"), () => theme.UseWindowsAccent, v => theme.UseWindowsAccent = v);
        w.AddCheck(L.T("Hell-/Dunkelmodus von Windows folgen", "Follow the light/dark mode of Windows"), () => theme.FollowSystemMode, v => theme.FollowSystemMode = v);
        w._rows.Children.Add(new TextBlock
        {
            Text = darkActive ? L.T("Farben für das dunkle Design", "Colors for the dark theme") : L.T("Farben für das helle Design", "Colors for the light theme"),
            FontWeight = FontWeights.SemiBold,
            Margin = new Thickness(0, 12, 0, 4),
        });
        if (darkActive)
        {
            w.AddRow(new Row(L.T("Hintergrund", "Background"), () => theme.Background, v => theme.Background = v!, "#B0202020", true, false));
            w.AddRow(new Row(L.T("Titelleiste", "Title bar"), () => theme.TitleBackground, v => theme.TitleBackground = v!, "#D0181818", true, false));
            w.AddRow(new Row(L.T("Schrift", "Text"), () => theme.Foreground, v => theme.Foreground = v!, "#FFF2F2F2", false, false));
        }
        else
        {
            w.AddRow(new Row(L.T("Hintergrund", "Background"), () => theme.LightBackground, v => theme.LightBackground = v!, "#B8F3F3F3", true, false));
            w.AddRow(new Row(L.T("Titelleiste", "Title bar"), () => theme.LightTitleBackground, v => theme.LightTitleBackground = v!, "#D8E4E4E4", true, false));
            w.AddRow(new Row(L.T("Schrift", "Text"), () => theme.LightForeground, v => theme.LightForeground = v!, "#FF1B1B1B", false, false));
        }
        w.AddRow(new Row(L.T("Akzent (ohne Windows-Akzent)", "Accent (without Windows accent)"), () => theme.Accent, v => theme.Accent = v!, "#FF4CC2FF", false, false));
        w.AddSlider(L.T("Eckenradius", "Corner radius"), 0, 20, () => theme.CornerRadius, v => theme.CornerRadius = v);
        w._rows.Children.Add(new TextBlock
        {
            Text = L.T("Paddocks mit eigenen Farben (Rechtsklick → Farbe) behalten diese.",
                "Paddocks with their own colors (right-click → Color) keep them."),
            Opacity = 0.7, FontSize = 11, Margin = new Thickness(0, 10, 0, 0), TextWrapping = TextWrapping.Wrap,
        });
        return w.ShowDialog() == true;
    }

    private void AddCheck(string text, Func<bool> get, Action<bool> set)
    {
        var original = get();
        _undo.Add(() => set(original));
        var box = new CheckBox { Content = text, IsChecked = original, Margin = new Thickness(0, 2, 0, 2) };
        box.Click += (_, _) => { set(box.IsChecked == true); _preview(); };
        _rows.Children.Add(box);
    }

    private void AddSlider(string label, double min, double max, Func<double> get, Action<double> set)
    {
        var original = get();
        _undo.Add(() => set(original));
        var value = new TextBlock { Width = 36, TextAlignment = TextAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
        var slider = new Slider { Minimum = min, Maximum = max, Value = original, Width = 200, IsSnapToTickEnabled = true, TickFrequency = 1, VerticalAlignment = VerticalAlignment.Center };
        value.Text = $"{original:0}";
        slider.ValueChanged += (_, e) => { set(e.NewValue); value.Text = $"{e.NewValue:0}"; _preview(); };
        _rows.Children.Add(Line(label, new StackPanel { Orientation = Orientation.Horizontal, Children = { slider, value } }));
    }

    private void AddRow(Row row)
    {
        var original = row.Get();
        _undo.Add(() => row.Set(original));
        string Current() => row.Get() ?? row.Fallback;

        var swatch = new Border { Width = 46, Height = 22, CornerRadius = new CornerRadius(4), BorderBrush = Brushes.Gray, BorderThickness = new Thickness(1) };
        var pick = new Button { Content = swatch, Padding = new Thickness(2), Margin = new Thickness(0, 0, 10, 0), ToolTip = L.T("Farbe wählen", "Choose color") };
        var alpha = new Slider { Minimum = 0, Maximum = 255, Width = 140, VerticalAlignment = VerticalAlignment.Center, Visibility = row.WithAlpha ? Visibility.Visible : Visibility.Collapsed, ToolTip = L.T("Deckkraft", "Opacity") };
        var alphaText = new TextBlock { Width = 40, TextAlignment = TextAlignment.Right, VerticalAlignment = VerticalAlignment.Center, Visibility = alpha.Visibility };
        var inherit = new CheckBox { Content = L.T("wie global", "same as global"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0), Visibility = row.Optional ? Visibility.Visible : Visibility.Collapsed };

        var updating = false;
        void Refresh()
        {
            updating = true;
            var color = Theme.ParseColor(Current()) ?? Colors.Gray;
            swatch.Background = new SolidColorBrush(color);
            alpha.Value = color.A;
            alphaText.Text = $"{color.A * 100 / 255} %";
            inherit.IsChecked = row.Optional && row.Get() is null;
            pick.IsEnabled = alpha.IsEnabled = !(row.Optional && row.Get() is null);
            updating = false;
        }

        void Apply(string? value)
        {
            row.Set(value);
            Refresh();
            _preview();
        }

        pick.Click += (_, _) =>
        {
            var c = Theme.ParseColor(Current()) ?? Colors.Gray;
            using var dialog = new System.Windows.Forms.ColorDialog
            {
                FullOpen = true,
                AnyColor = true,
                Color = System.Drawing.Color.FromArgb(c.R, c.G, c.B),
            };
            if (dialog.ShowDialog() != System.Windows.Forms.DialogResult.OK) return;
            Apply($"#{c.A:X2}{dialog.Color.R:X2}{dialog.Color.G:X2}{dialog.Color.B:X2}");
        };
        alpha.ValueChanged += (_, e) =>
        {
            if (updating) return;
            var c = Theme.ParseColor(Current()) ?? Colors.Gray;
            Apply($"#{(byte)e.NewValue:X2}{c.R:X2}{c.G:X2}{c.B:X2}");
        };
        inherit.Click += (_, _) => Apply(inherit.IsChecked == true ? null : row.Fallback);

        Refresh();
        _rows.Children.Add(Line(row.Label, new StackPanel { Orientation = Orientation.Horizontal, Children = { pick, alpha, alphaText, inherit } }));
    }

    private static FrameworkElement Line(string label, FrameworkElement content)
    {
        var grid = new Grid { Margin = new Thickness(0, 4, 0, 4) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(190) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var text = new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center };
        Grid.SetColumn(content, 1);
        grid.Children.Add(text);
        grid.Children.Add(content);
        return grid;
    }
}
