using System.Globalization;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Paddock.Plugins;

namespace Paddock.SamplePlugin;

/// <summary>
/// One clock. Paddock calls all members on the UI thread.
/// <see cref="IWidgetValues"/> is optional; it makes the time available on Stream Deck keys.
/// </summary>
internal sealed class ClockWidget : IWidget, IWidgetValues
{
    private readonly IWidgetContext _context;
    private readonly TextBlock _time;
    private readonly TextBlock _date;
    private readonly DispatcherTimer _timer;
    private string _format = ClockPlugin.DefaultFormat;

    public ClockWidget(IWidgetContext context)
    {
        _context = context;

        // Theme brushes instead of fixed colours, and no background: the paddock draws it.
        _time = new TextBlock
        {
            FontSize = 34,
            FontWeight = FontWeights.SemiBold,
            Foreground = context.Theme.Foreground,
            HorizontalAlignment = HorizontalAlignment.Center,
        };
        _date = new TextBlock
        {
            FontSize = 13,
            Foreground = context.Theme.Muted,
            HorizontalAlignment = HorizontalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
        };
        View = new StackPanel
        {
            Margin = new Thickness(8),
            VerticalAlignment = VerticalAlignment.Center,
            Children = { _time, _date },
        };

        // A DispatcherTimer ticks on the UI thread, so the TextBlocks can be updated directly.
        _timer = new DispatcherTimer(DispatcherPriority.Normal, context.Dispatcher) { Interval = TimeSpan.FromSeconds(1) };
        _timer.Tick += (_, _) => UpdateTime();

        ApplySettings(context.Settings);
        _timer.Start();
    }

    public FrameworkElement View { get; }

    public IReadOnlyList<WidgetValue> Values => [new WidgetValue("time", "Time", _time.Text)];

    public void ApplySettings(JsonObject settings)
    {
        // Users edit settings by hand: a missing key or a wrong type must not break the widget.
        _format = settings["format"] is JsonValue f && f.TryGetValue(out string? format) && IsValidFormat(format)
            ? format
            : ClockPlugin.DefaultFormat;
        var showDate = settings["showDate"] is not JsonValue d || !d.TryGetValue(out bool show) || show;
        _date.Visibility = showDate ? Visibility.Visible : Visibility.Collapsed;
        UpdateTime();
    }

    // A fullscreen game runs or the paddock is hidden: use no CPU until it is visible again.
    public void SetPaused(bool paused)
    {
        if (paused)
        {
            _timer.Stop();
            return;
        }
        UpdateTime();
        _timer.Start();
    }

    // Also called when the configuration is reloaded; a timer left running would keep the widget alive.
    public void Dispose() => _timer.Stop();

    private void UpdateTime()
    {
        var now = DateTime.Now;
        _time.Text = now.ToString(_format, CultureInfo.CurrentCulture);
        _date.Text = now.ToString("D", CultureInfo.CurrentCulture);
    }

    private bool IsValidFormat(string format)
    {
        if (string.IsNullOrWhiteSpace(format)) return false;
        try
        {
            _ = DateTime.Now.ToString(format, CultureInfo.CurrentCulture);
            return true;
        }
        catch (FormatException)
        {
            _context.Log($"\"{format}\" is not a valid time format, using {ClockPlugin.DefaultFormat}."); // goes to paddock.log
            return false;
        }
    }
}
