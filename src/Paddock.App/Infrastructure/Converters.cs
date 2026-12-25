using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace Paddock.App.Infrastructure;

public sealed class BoolToVisibilityConverter : IValueConverter
{
    public bool Invert { get; set; }

    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        (value is true) ^ Invert ? Visibility.Visible : Visibility.Collapsed;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        (value is Visibility.Visible) ^ Invert;
}

public sealed class CornerRadiusConverter : IValueConverter
{
    /// <summary>"Top" rounds only the upper corners (title bar).</summary>
    public string Part { get; set; } = "All";

    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        var r = value is double d ? d : 0;
        return Part == "Top" ? new CornerRadius(r, r, 0, 0) : new CornerRadius(r);
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotSupportedException();
}

/// <summary>Visible when the paddock shows items (value 0 = IsItems) and has none (value 1 = count).</summary>
public sealed class EmptyHintConverter : IMultiValueConverter
{
    public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture) =>
        values is [true, int count] && count == 0 ? Visibility.Visible : Visibility.Collapsed;

    public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture) => throw new NotSupportedException();
}

public sealed class ZeroToVisibleConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is int n && n == 0 ? Visibility.Visible : Visibility.Collapsed;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotSupportedException();
}
