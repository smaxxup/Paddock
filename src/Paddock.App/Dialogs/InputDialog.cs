using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace Paddock.App.Dialogs;

/// <summary>Minimal modal text prompt.</summary>
internal static class InputDialog
{
    public static string? Ask(string title, string label, string initial)
    {
        var box = new TextBox { Text = initial, Margin = new Thickness(0, 6, 0, 12), MinWidth = 280 };
        var ok = new Button { Content = "OK", IsDefault = true, MinWidth = 80, Margin = new Thickness(0, 0, 8, 0) };
        var cancel = new Button { Content = L.T("Abbrechen", "Cancel"), IsCancel = true, MinWidth = 80 };
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Children = { ok, cancel } };
        var window = new Window
        {
            Title = title,
            SizeToContent = SizeToContent.WidthAndHeight,
            ResizeMode = ResizeMode.NoResize,
            WindowStartupLocation = WindowStartupLocation.CenterScreen,
            Topmost = true,
            Content = new StackPanel { Margin = new Thickness(16), Children = { new TextBlock { Text = label }, box, buttons } },
        };
        ok.Click += (_, _) => window.DialogResult = true;
        window.Loaded += (_, _) => { window.Activate(); box.Focus(); box.SelectAll(); Keyboard.Focus(box); };
        return window.ShowDialog() == true ? box.Text : null;
    }
}
