using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using Paddock.App.Interop;
using Paddock.Core.Layout;

namespace Paddock.App.Dialogs;

/// <summary>Click-through rectangle shown while right-dragging on the desktop to create a paddock.</summary>
internal sealed class RubberBandWindow : Window
{
    private const long WS_EX_TRANSPARENT = 0x20, WS_EX_LAYERED = 0x80000;
    private IntPtr _hwnd;

    public RubberBandWindow()
    {
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ShowInTaskbar = false;
        ShowActivated = false;
        Topmost = true;
        Content = new System.Windows.Controls.Border
        {
            Background = new SolidColorBrush(Color.FromArgb(0x40, 0x4C, 0xC2, 0xFF)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(0xC0, 0x4C, 0xC2, 0xFF)),
            BorderThickness = new Thickness(1.5),
            CornerRadius = new CornerRadius(6),
        };
        SourceInitialized += (_, _) =>
        {
            _hwnd = new WindowInteropHelper(this).Handle;
            var ex = Native.GetWindowLongPtr(_hwnd, Native.GWL_EXSTYLE).ToInt64();
            Native.SetWindowLongPtr(_hwnd, Native.GWL_EXSTYLE,
                new IntPtr(ex | WS_EX_TRANSPARENT | WS_EX_LAYERED | Native.WS_EX_TOOLWINDOW | Native.WS_EX_NOACTIVATE));
        };
    }

    public void ShowAt(PixelRect? rect)
    {
        if (rect is not { } r) { Hide(); return; }
        if (!IsVisible) Show();
        Native.SetWindowPos(_hwnd, new IntPtr(-1) /* HWND_TOPMOST */, r.X, r.Y, Math.Max(r.Width, 1), Math.Max(r.Height, 1), Native.SWP_NOACTIVATE);
    }
}
