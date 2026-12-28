using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Paddock.Plugins;

namespace Paddock.Widgets;

/// <summary>Shows and controls whatever plays on this PC (Spotify, browsers, media players), via Windows' media sessions.</summary>
public sealed class MediaPlugin : IWidgetPlugin
{
    public string Id => "media";
    public string DisplayName => L.T("Mediensteuerung", "Media control");
    public string Description => L.T("Was auf diesem PC läuft, mit Cover, Zurück, Wiedergabe/Pause und Weiter.",
        "What is playing on this PC, with cover, previous, play/pause and next.");
    public string SettingsHelp => L.T("showCover: Cover anzeigen. showProgress: Zeitleiste anzeigen (true oder false).",
        "showCover: show the cover. showProgress: show the time bar (true or false).");

    public JsonObject CreateDefaultSettings() => WidgetSettings.Write(new MediaConfig());

    public IWidget Create(IWidgetContext context) => new Widget(context);

    private sealed class Widget : IWidget, IWidgetValues
    {
        private const double CoverSize = 72;
        private static readonly FontFamily Icons = new("Segoe Fluent Icons, Segoe MDL2 Assets");

        private readonly IWidgetContext _context;
        private readonly DispatcherTimer _settle = new() { Interval = TimeSpan.FromMilliseconds(200) };
        private readonly DispatcherTimer _clock = new() { Interval = TimeSpan.FromSeconds(1) };
        private readonly Grid _content = new() { Margin = new Thickness(12, 4, 12, 10) };
        private readonly Image _cover = new() { Stretch = Stretch.UniformToFill };
        private readonly Border _coverFrame;
        private readonly TextBlock _title = new() { FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis };
        private readonly TextBlock _artist = new() { Opacity = 0.85, TextTrimming = TextTrimming.CharacterEllipsis };
        private readonly TextBlock _app = new() { FontSize = 10, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center, Background = Brushes.Transparent };
        private readonly Border _bar = new();
        private readonly TextBlock _time = new() { FontSize = 10 };
        private readonly StackPanel _progress;
        private readonly TextBlock _empty = new() { Margin = new Thickness(12, 6, 12, 8), TextWrapping = TextWrapping.Wrap };
        private readonly Button _previous, _toggle, _next;
        private MediaConfig _config;
        private MediaSource? _source;
        private MediaSnapshot? _shown;
        private byte[]? _coverBytes;
        private string? _wanted, _error;
        private bool _reading, _again;

        public Widget(IWidgetContext context)
        {
            _context = context;
            _config = WidgetSettings.Read<MediaConfig>(context.Settings);
            var theme = context.Theme;
            foreach (var text in new[] { _title, _artist }) text.Foreground = theme.Foreground;
            foreach (var text in new[] { _app, _time, _empty }) text.Foreground = theme.Muted;

            _previous = IconButton("\uE892", L.T("Zurück", "Previous"), MediaCommand.Previous);
            _toggle = IconButton("\uE768", "", MediaCommand.Toggle);
            _next = IconButton("\uE893", L.T("Weiter", "Next"), MediaCommand.Next);
            _coverFrame = new Border { Width = CoverSize, Height = CoverSize, Margin = new Thickness(0, 0, 10, 0), VerticalAlignment = VerticalAlignment.Top, Child = _cover, Clip = new RectangleGeometry(new Rect(0, 0, CoverSize, CoverSize), 5, 5) };
            _progress = new StackPanel { Children = { _bar, _time } };
            _app.MouseLeftButtonUp += (_, _) => SwitchPlayer();

            var controls = new DockPanel { Margin = new Thickness(-6, 2, 0, 0) };
            var buttons = new StackPanel { Orientation = Orientation.Horizontal, Children = { _previous, _toggle, _next } };
            DockPanel.SetDock(buttons, Dock.Left);
            _app.HorizontalAlignment = HorizontalAlignment.Right;
            controls.Children.Add(buttons);
            controls.Children.Add(_app);
            var right = new StackPanel { Children = { _title, _artist, controls } };
            _content.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            _content.ColumnDefinitions.Add(new ColumnDefinition());
            _content.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            _content.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            Grid.SetColumn(right, 1);
            Grid.SetRow(_progress, 1);
            Grid.SetColumnSpan(_progress, 2);
            _content.Children.Add(_coverFrame);
            _content.Children.Add(right);
            _content.Children.Add(_progress);
            View = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = new StackPanel { Children = { _empty, _content } } };

            // A track change arrives as several events within a moment.
            _settle.Tick += async (_, _) => { _settle.Stop(); await ReadAsync(); };
            _clock.Tick += (_, _) => RenderProgress();
            Render();
            Start();
        }

        public FrameworkElement View { get; }

        public IReadOnlyList<WidgetValue> Values => _shown?.Current is not { } m ? [new WidgetValue("title", L.T("Titel", "Title"), "–")] :
        [
            new WidgetValue("title", L.T("Titel", "Title"), m.Title, WidgetLevel.None, m.HasProgress ? m.ShareAt(DateTimeOffset.Now) : null),
            new WidgetValue("artist", L.T("Interpret", "Artist"), m.Artist),
            new WidgetValue("state", L.T("Wiedergabe", "Playback"), m.Playing ? L.T("läuft", "playing") : L.T("Pause", "paused")),
        ];

        public void ApplySettings(JsonObject settings)
        {
            _config = WidgetSettings.Read<MediaConfig>(settings);
            Render();
        }

        public void SetPaused(bool paused)
        {
            if (paused) Stop();
            else if (_source is null) Start();
        }

        public void Dispose() => Stop();

        private void Start()
        {
            if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 17763))
            {
                _error = L.T("erst ab Windows 10, Version 1809", "needs Windows 10, version 1809 or later");
                Render();
                return;
            }
            var source = _source = new MediaSource();
            source.Changed += () => _context.Dispatcher.BeginInvoke(() => { if (ReferenceEquals(source, _source)) _settle.Start(); });
            _ = ReadAsync();
        }

        private void Stop()
        {
            _settle.Stop();
            _clock.Stop();
            _source?.Dispose();
            _source = null;
        }

        private async Task ReadAsync()
        {
            if (_reading) { _again = true; return; }
            _reading = true;
            try
            {
                do
                {
                    _again = false;
                    if (_source is not { } source) return;
                    try
                    {
                        var snapshot = await source.ReadAsync(_wanted);
                        if (!ReferenceEquals(source, _source)) { _again = true; continue; } // paused and resumed meanwhile
                        (_shown, _error) = (snapshot, null);
                    }
                    catch (Exception ex) // COM errors of any kind: service stopped, player ended in the middle, Windows without media features
                    {
                        if (ex.Message != _error) _context.Log(ex.Message);
                        (_shown, _error) = (null, ex.Message);
                    }
                    Render();
                }
                while (_again);
            }
            finally { _reading = false; }
        }

        private async Task SendAsync(MediaCommand command)
        {
            if (_source is not { } source) return;
            try { await source.SendAsync(command); } // the player answers with a change event
            catch (Exception ex) { _context.Log(ex.Message); }
        }

        private void SwitchPlayer()
        {
            if (_shown is not { Apps.Count: > 1 } shown) return;
            _wanted = MediaText.Next(shown.Apps, shown.Current?.AppId);
            _ = ReadAsync();
        }

        // --- view -----------------------------------------------------------------------------------------

        private Button IconButton(string glyph, string tip, MediaCommand command)
        {
            // Only a glyph on a round hover area; WPF's default button would look foreign on a paddock.
            var area = new FrameworkElementFactory(typeof(Border), "area");
            area.SetValue(Border.CornerRadiusProperty, new CornerRadius(15));
            area.SetValue(Border.BackgroundProperty, Brushes.Transparent);
            var content = new FrameworkElementFactory(typeof(ContentPresenter));
            content.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            content.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            area.AppendChild(content);
            var template = new ControlTemplate(typeof(Button)) { VisualTree = area };
            var hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            hover.Setters.Add(new Setter(Border.BackgroundProperty, new SolidColorBrush(Color.FromArgb(0x30, 0x80, 0x80, 0x80)), "area"));
            var disabled = new Trigger { Property = UIElement.IsEnabledProperty, Value = false };
            disabled.Setters.Add(new Setter(UIElement.OpacityProperty, 0.35));
            template.Triggers.Add(hover);
            template.Triggers.Add(disabled);

            var button = new Button
            {
                Content = glyph, ToolTip = tip, Template = template, Width = 30, Height = 30, FontFamily = Icons, FontSize = 14,
                Foreground = _context.Theme.Foreground, Focusable = false, Cursor = Cursors.Hand,
            };
            button.Click += async (_, _) => await SendAsync(command);
            return button;
        }

        private void Render()
        {
            var media = _shown?.Current;
            _content.Visibility = media is null ? Visibility.Collapsed : Visibility.Visible;
            _empty.Visibility = media is null ? Visibility.Visible : Visibility.Collapsed;
            _empty.Text = _error is not null ? L.T($"Windows liefert keine Mediendaten: {_error}", $"Windows provides no media data: {_error}")
                : L.T("Gerade läuft nichts.", "Nothing is playing.");
            _clock.IsEnabled = media is { Playing: true, HasProgress: true } && _config.ShowProgress && _source is not null;
            if (media is null) return;

            var app = MediaText.AppName(media.AppId);
            _title.Text = media.Title.Length > 0 ? media.Title : app;
            _title.ToolTip = _title.Text;
            _artist.Text = media.Artist;
            _artist.ToolTip = media.Artist.Length > 0 ? media.Artist : null;
            var several = _shown!.Apps.Count > 1;
            _app.Text = several ? $"{app} ›" : app;
            _app.Cursor = several ? Cursors.Hand : null;
            _app.ToolTip = several ? L.T("Klick: nächster Player", "Click: next player") : null;
            _previous.IsEnabled = media.CanPrevious;
            _toggle.IsEnabled = media.CanToggle;
            _next.IsEnabled = media.CanNext;
            _toggle.Content = media.Playing ? "\uE769" : "\uE768";
            _toggle.ToolTip = media.Playing ? L.T("Pause", "Pause") : L.T("Wiedergabe", "Play");
            RenderCover(_shown.Cover);
            RenderProgress();
        }

        private void RenderCover(byte[]? bytes)
        {
            if (!(_coverBytes ?? []).AsSpan().SequenceEqual(bytes)) // decoding again at every pause would flicker
            {
                _coverBytes = bytes;
                _cover.Source = Decode(bytes);
            }
            _coverFrame.Visibility = _config.ShowCover && _cover.Source is not null ? Visibility.Visible : Visibility.Collapsed;
        }

        private static BitmapImage? Decode(byte[]? bytes)
        {
            if (bytes is not { Length: > 0 }) return null;
            try
            {
                var image = new BitmapImage();
                image.BeginInit();
                image.StreamSource = new MemoryStream(bytes);
                image.DecodePixelHeight = (int)CoverSize * 2; // enough for 200 % scaling
                image.CacheOption = BitmapCacheOption.OnLoad;
                image.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
                image.EndInit();
                image.Freeze();
                return image;
            }
            catch (Exception ex) when (ex is NotSupportedException or IOException or ArgumentException or OverflowException or System.Runtime.InteropServices.COMException) { return null; } // broken picture
        }

        private void RenderProgress()
        {
            var visible = _config.ShowProgress && _shown?.Current is { HasProgress: true };
            _progress.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
            if (!visible) return;
            var media = _shown!.Current!;
            var now = DateTimeOffset.Now;
            _bar.Child = LevelBar.Create(media.ShareAt(now), _context.Theme.Accent, _context.Theme.Muted);
            _time.Text = $"{MediaText.Time(media.PositionAt(now))} / {MediaText.Time(media.Duration)}";
        }
    }
}
