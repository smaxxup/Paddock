using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Paddock.Widgets;

/// <summary>A thin bar for a share of 0..1 that follows the width of the paddock.</summary>
internal static class LevelBar
{
    public static FrameworkElement Create(double share, Brush fill, Brush track)
    {
        share = Math.Clamp(share, 0, 1);
        var bar = new Grid { Height = 4, Margin = new Thickness(0, 4, 0, 1) };
        bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(share, GridUnitType.Star) });
        bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1 - share, GridUnitType.Star) });
        var back = new Border { Background = track, Opacity = 0.3, CornerRadius = new CornerRadius(2) };
        Grid.SetColumnSpan(back, 2);
        bar.Children.Add(back);
        bar.Children.Add(new Border { Background = fill, CornerRadius = new CornerRadius(2) });
        return bar;
    }
}
