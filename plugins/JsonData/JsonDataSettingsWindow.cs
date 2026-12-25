using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using Paddock.Plugins;

namespace Paddock.Widgets;

/// <summary>
/// Settings for the JSON data widget: address, secret and headers, then "fetch" lists every value of the
/// response; a click adds one. Each shown value gets label, format, unit, thresholds and texts, with a live preview.
/// </summary>
internal sealed class JsonDataSettingsWindow : Window
{
    private const int MaxListed = 500;
    private static readonly string[] Formats = ["", "{0:0.0}", "{0:N0}", "{0:P0}", "{0:P1}", "bytes", "duration"];
    private static readonly double[] Columns = [0, 104, 60, 66, 66, 130, 50, 84]; // 0 = star

    private readonly JsonObject _original;
    private readonly DataWidgetConfig _config;
    private readonly ComboBox _template = new() { Width = 260, DisplayMemberPath = nameof(DataWidgetTemplate.Name), ItemsSource = DataWidgetTemplate.All };
    private readonly TextBlock _hint = new() { FontSize = 11, Foreground = Brushes.Gray, Margin = new Thickness(0, 4, 0, 8), TextWrapping = TextWrapping.Wrap };
    private readonly TextBox _url = new() { Margin = new Thickness(0, 2, 0, 8) };
    private readonly PasswordBox _secret = new() { Margin = new Thickness(0, 2, 0, 2) };
    private readonly TextBlock _secretHint = new() { FontSize = 11, Foreground = Brushes.Gray, TextWrapping = TextWrapping.Wrap };
    private readonly TextBox _headers = new() { AcceptsReturn = true, Height = 46, Margin = new Thickness(0, 2, 0, 0), VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
    private readonly TextBox _interval = new() { Width = 50, Margin = new Thickness(6, 0, 6, 0), VerticalContentAlignment = VerticalAlignment.Center };
    private readonly CheckBox _selfSigned = new()
    {
        Content = L.T("Selbstsigniertes HTTPS-Zertifikat erlauben", "Allow self-signed HTTPS certificate"),
        Margin = new Thickness(20, 0, 0, 0),
        VerticalAlignment = VerticalAlignment.Center,
        ToolTip = L.T("Für Proxmox, NAS & Co.: Das Zertifikat wird beim ersten Abruf gemerkt; meldet sich später ein anderes, wird nichts gesendet.",
            "For Proxmox, NAS etc.: the certificate is remembered on the first request; if a different one shows up later, nothing is sent."),
    };
    private readonly Button _fetch = new() { Content = L.T("Abrufen und Werte anzeigen", "Fetch and show values"), Padding = new Thickness(10, 3, 10, 3), HorizontalAlignment = HorizontalAlignment.Left };
    private readonly TextBlock _status = new() { Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap };
    private readonly StackPanel _itemList = new();
    private readonly TextBox _search = new() { MinWidth = 220 };
    private readonly StackPanel _leafList = new();
    private readonly List<DataItemConfig> _items;
    private readonly Dictionary<DataItemConfig, TextBlock> _previews = [];
    private List<JsonLeaf> _leaves = [];
    private JsonNode? _data;
    private string _pin;

    public JsonObject? Result { get; private set; }

    public JsonDataSettingsWindow(JsonObject current)
    {
        _original = current;
        _config = WidgetSettings.Read<DataWidgetConfig>(current);
        _items = [.. _config.Items];
        _pin = _config.CertFingerprint;

        Title = L.T("JSON-Daten – Einstellungen", "JSON data – Settings");
        Width = 900;
        Height = 800;
        MinWidth = 720;
        MinHeight = 560;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Topmost = true;

        _url.Text = _config.Url;
        _headers.Text = DataWidget.FormatHeaders(_config.Headers);
        _interval.Text = _config.IntervalSeconds.ToString();
        _selfSigned.IsChecked = _config.AllowSelfSigned;
        _secretHint.Text = _config.Secret.Length == 0
            ? L.T("Token, API-Schlüssel oder Passwort. Wird verschlüsselt gespeichert; mit {secret} in Adresse oder Header einsetzen.",
                "Token, API key or password. Stored encrypted; insert it into address or headers with {secret}.")
            : L.T("Ein Geheimnis ist gespeichert (verschlüsselt). Leer lassen, um es zu behalten.",
                "A secret is stored (encrypted). Leave empty to keep it.");
        _hint.Text = L.T("Vorlage wählen oder Adresse direkt eintragen, dann „Abrufen“ und die gewünschten Werte anklicken.",
            "Choose a template or enter an address, then “Fetch” and click the values you want.");

        _template.SelectionChanged += (_, _) => ApplyServiceTemplate();
        _fetch.Click += async (_, _) => await FetchAsync();
        _search.TextChanged += (_, _) => RebuildLeaves();

        var save = new Button { Content = L.T("Speichern", "Save"), IsDefault = true, MinWidth = 90, Margin = new Thickness(0, 0, 8, 0) };
        var cancel = new Button { Content = L.T("Abbrechen", "Cancel"), IsCancel = true, MinWidth = 90 };
        save.Click += (_, _) => Save();

        var secretColumn = new StackPanel { Margin = new Thickness(0, 0, 12, 0), Children = { new TextBlock { Text = L.T("Geheimnis", "Secret") }, _secret, _secretHint } };
        var headerColumn = new StackPanel { Children = { new TextBlock { Text = L.T("Header (eine Zeile je Header: Name: Wert)", "Headers (one per line: Name: Value)") }, _headers } };
        var credentials = new Grid { Margin = new Thickness(0, 0, 0, 8) };
        credentials.ColumnDefinitions.Add(new ColumnDefinition());
        credentials.ColumnDefinitions.Add(new ColumnDefinition());
        Grid.SetColumn(headerColumn, 1);
        credentials.Children.Add(secretColumn);
        credentials.Children.Add(headerColumn);

        var top = new StackPanel
        {
            Children =
            {
                new StackPanel { Orientation = Orientation.Horizontal, Children = { new TextBlock { Text = L.T("Vorlage:", "Template:"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) }, _template } },
                _hint,
                new TextBlock { Text = L.T("Adresse (GET, liefert JSON)", "Address (GET, returns JSON)") }, _url,
                credentials,
                new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Margin = new Thickness(0, 0, 0, 10),
                    Children = { new TextBlock { Text = L.T("Abruf alle", "Fetch every"), VerticalAlignment = VerticalAlignment.Center }, _interval, new TextBlock { Text = L.T("Sekunden", "seconds"), VerticalAlignment = VerticalAlignment.Center }, _selfSigned },
                },
                new DockPanel { Margin = new Thickness(0, 0, 0, 10), Children = { _fetch, _status } },
            },
        };
        var bottom = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 10, 0, 0), Children = { save, cancel } };

        var addManual = new Button { Content = L.T("+ Pfad von Hand", "+ Path by hand"), Padding = new Thickness(8, 1, 8, 1), HorizontalAlignment = HorizontalAlignment.Right };
        addManual.Click += (_, _) => AddItem("$", L.T("Wert", "Value"));
        var middle = new Grid();
        middle.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        middle.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1.1, GridUnitType.Star) });
        middle.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        middle.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        Place(middle, 0, new DockPanel { Margin = new Thickness(0, 0, 0, 4), Children = { Docked(Bold(L.T("Angezeigte Werte", "Displayed values")), Dock.Left), addManual } });
        Place(middle, 1, Framed(new DockPanel { Children = { Docked(ColumnHeader(), Dock.Top), new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = _itemList } } }));
        Place(middle, 2, new DockPanel
        {
            Margin = new Thickness(0, 10, 0, 4),
            Children = { Docked(Bold(L.T("Werte in der Antwort – Klick fügt hinzu", "Values in the response – click to add")), Dock.Left), new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Children = { new TextBlock { Text = L.T("Suchen:", "Search:"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) }, _search } } },
        });
        Place(middle, 3, Framed(new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = _leafList }));

        var root = new DockPanel { Margin = new Thickness(14) };
        DockPanel.SetDock(top, Dock.Top);
        DockPanel.SetDock(bottom, Dock.Bottom);
        root.Children.Add(top);
        root.Children.Add(bottom);
        root.Children.Add(middle);
        Content = root;

        RebuildItems();
        RebuildLeaves();
        Loaded += async (_, _) => { if (!string.IsNullOrWhiteSpace(_config.Url) && _config.Url != "https://") await FetchAsync(); };
    }

    // --- layout helpers -------------------------------------------------------------------------------------

    private static TextBlock Bold(string text) => new() { Text = text, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center };

    private static T Docked<T>(T element, Dock dock) where T : UIElement
    {
        DockPanel.SetDock(element, dock);
        return element;
    }

    private static void Place(Grid grid, int row, UIElement element)
    {
        Grid.SetRow(element, row);
        grid.Children.Add(element);
    }

    private static Border Framed(UIElement content) =>
        new() { BorderBrush = Brushes.LightGray, BorderThickness = new Thickness(1), Padding = new Thickness(4), Child = content };

    private static Grid ColumnGrid()
    {
        var grid = new Grid();
        foreach (var width in Columns)
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = width == 0 ? new GridLength(1, GridUnitType.Star) : new GridLength(width) });
        return grid;
    }

    private static UIElement ColumnHeader()
    {
        var grid = ColumnGrid();
        grid.Margin = new Thickness(2, 0, 2, 4);
        string[] titles = [L.T("Beschriftung / Pfad → Vorschau", "Label / path → preview"), "Format", L.T("Einheit", "Unit"), L.T("Gelb wenn", "Yellow if"), L.T("Rot wenn", "Red if"), L.T("Texte (1=an, 0=aus)", "Texts (1=on, 0=off)"), L.T("Verlauf", "History"), ""];
        for (var i = 0; i < titles.Length; i++)
        {
            var text = new TextBlock { Text = titles[i], FontSize = 11, Foreground = Brushes.Gray, Margin = new Thickness(2, 0, 4, 0) };
            Grid.SetColumn(text, i);
            grid.Children.Add(text);
        }
        grid.ToolTip = L.T(
            "Gelb/Rot: z. B. „> 80“ oder „< 1“. Format: {0:0.0} = eine Nachkommastelle, {0:P0} = Prozent aus 0…1, " +
            "bytes = KB/MB/GB, duration = Sekunden als Dauer. Texte ersetzen Rohwerte, z. B. 1=online, 0=offline.",
            "Yellow/red: e.g. “> 80” or “< 1”. Format: {0:0.0} = one decimal, {0:P0} = percent of 0…1, " +
            "bytes = KB/MB/GB, duration = seconds as a duration. Texts replace raw values, e.g. 1=online, 0=offline.");
        return grid;
    }

    // --- template and fetch ------------------------------------------------------------------------------

    private void ApplyServiceTemplate()
    {
        if (_template.SelectedItem is not DataWidgetTemplate t) return;
        _url.Text = t.Url;
        _headers.Text = DataWidget.FormatHeaders(new Dictionary<string, string>(t.Headers));
        _selfSigned.IsChecked = t.AllowSelfSigned;
        _hint.Text = t.Hint;
        _url.Focus();
    }

    private DataWidgetConfig RequestConfig() => new()
    {
        Url = _url.Text.Trim(),
        Headers = DataWidget.ParseHeaders(_headers.Text),
        AllowSelfSigned = _selfSigned.IsChecked == true,
        CertFingerprint = SameServer(_url.Text, _config.Url) ? _pin : "",
    };

    private static bool SameServer(string a, string b) =>
        Uri.TryCreate(a.Trim(), UriKind.Absolute, out var x) && Uri.TryCreate(b.Trim(), UriKind.Absolute, out var y)
        && Uri.Compare(x, y, UriComponents.SchemeAndServer, UriFormat.Unescaped, StringComparison.OrdinalIgnoreCase) == 0;

    private string? CurrentSecret() => _secret.Password.Length > 0 ? _secret.Password.Trim() : WidgetSettings.Unprotect(_config.Secret);

    private async Task FetchAsync()
    {
        var config = RequestConfig();
        _fetch.IsEnabled = false;
        _status.Foreground = Brushes.Gray;
        _status.Text = L.T("Rufe ab …", "Fetching …");
        try
        {
            using var source = new JsonDataSource(config);
            _data = await source.FetchAsync(CurrentSecret(), CancellationToken.None);
            _leaves = DataWidget.Leaves(_data);
            _status.Foreground = Brushes.SeaGreen;
            _status.Text = L.T($"{_leaves.Count} Werte gefunden.", $"{_leaves.Count} values found.");
            if (source.NewPin is { } pin)
            {
                _pin = pin;
                _config.Url = config.Url; // the pin belongs to this server now
                _status.Text += L.T($" Zertifikat gemerkt ({pin[..16]}…).", $" Certificate remembered ({pin[..16]}…).");
            }
        }
        catch (DataSourceException ex)
        {
            _data = null;
            _leaves = [];
            _status.Foreground = Brushes.Firebrick;
            _status.Text = ex.Message;
            if (ex.CertificateChanged && ConfirmNewCertificate())
            {
                _pin = "";
                _config.Url = config.Url;
                _fetch.IsEnabled = true;
                await FetchAsync(); // pins the new certificate
                return;
            }
        }
        finally
        {
            _fetch.IsEnabled = true;
        }
        RebuildLeaves();
        UpdatePreviews();
    }

    private bool ConfirmNewCertificate() =>
        MessageBox.Show(this,
            L.T(
                "Der Server meldet sich mit einem anderen HTTPS-Zertifikat als beim letzten Mal.\n\n" +
                "Das ist normal, wenn du das Zertifikat erneuert oder den Server neu installiert hast. Sonst könnte sich ein anderes Gerät " +
                "als dein Server ausgeben.\n\nNeues Zertifikat akzeptieren und merken?",
                "The server presents a different HTTPS certificate than last time.\n\n" +
                "That is normal if you renewed the certificate or reinstalled the server. Otherwise another device could be posing " +
                "as your server.\n\nAccept and remember the new certificate?"),
            L.T("Zertifikat geändert", "Certificate changed"), MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) == MessageBoxResult.Yes;

    // --- response values -------------------------------------------------------------------------------

    private void RebuildLeaves()
    {
        _leafList.Children.Clear();
        if (_data is null)
        {
            _leafList.Children.Add(new TextBlock { Text = L.T("Noch nichts abgerufen.", "Nothing fetched yet."), Foreground = Brushes.Gray, Margin = new Thickness(4) });
            return;
        }
        var query = _search.Text.Trim();
        var used = _items.Select(i => i.Path).ToHashSet(StringComparer.Ordinal);
        var visible = _leaves.Where(l => query.Length == 0
                                         || l.Path.Contains(query, StringComparison.OrdinalIgnoreCase)
                                         || l.Preview.Contains(query, StringComparison.CurrentCultureIgnoreCase)).ToList();
        foreach (var leaf in visible.Take(MaxListed))
        {
            var added = used.Contains(leaf.Path);
            var row = new Border
            {
                Padding = new Thickness(6, 3, 6, 3),
                Cursor = added ? Cursors.Arrow : Cursors.Hand,
                Background = Brushes.Transparent,
                Opacity = added ? 0.45 : 1,
                ToolTip = added ? L.T("Bereits hinzugefügt", "Already added") : L.T("Klicken zum Hinzufügen", "Click to add"),
                Child = new DockPanel
                {
                    Children =
                    {
                        Docked(new TextBlock { Text = leaf.Path, Width = 420, TextTrimming = TextTrimming.CharacterEllipsis, FontFamily = new FontFamily("Consolas") }, Dock.Left),
                        new TextBlock { Text = leaf.Preview, Foreground = leaf.IsNumber ? Brushes.SteelBlue : Brushes.DimGray, TextTrimming = TextTrimming.CharacterEllipsis },
                    },
                },
            };
            if (!added)
            {
                row.MouseEnter += (_, _) => row.Background = new SolidColorBrush(Color.FromArgb(0x22, 0x33, 0x88, 0xDD));
                row.MouseLeave += (_, _) => row.Background = Brushes.Transparent;
                row.MouseLeftButtonUp += (_, _) => AddItem(leaf.Path, DataWidget.LabelFor(leaf.Path));
            }
            _leafList.Children.Add(row);
        }
        if (visible.Count > MaxListed)
            _leafList.Children.Add(new TextBlock { Text = L.T($"… und {visible.Count - MaxListed} weitere – Suche verfeinern.", $"… and {visible.Count - MaxListed} more – refine your search."), Foreground = Brushes.Gray, Margin = new Thickness(4, 6, 0, 0) });
        if (visible.Count == 0)
            _leafList.Children.Add(new TextBlock { Text = L.T("Nichts gefunden.", "Nothing found."), Foreground = Brushes.Gray, Margin = new Thickness(4) });
    }

    // --- shown values ------------------------------------------------------------------------------------

    private void AddItem(string path, string label)
    {
        _items.Add(new DataItemConfig { Path = path, Label = label });
        RebuildItems();
        RebuildLeaves();
    }

    private void RebuildItems()
    {
        _itemList.Children.Clear();
        _previews.Clear();
        if (_items.Count == 0)
            _itemList.Children.Add(new TextBlock { Text = L.T("Noch keine Werte – abrufen und unten anklicken.", "No values yet – fetch and click some below."), Foreground = Brushes.Gray, Margin = new Thickness(4) });
        for (var i = 0; i < _items.Count; i++) _itemList.Children.Add(ItemRow(_items[i], i));
        UpdatePreviews();
    }

    private UIElement ItemRow(DataItemConfig item, int index)
    {
        var grid = ColumnGrid();
        grid.Margin = new Thickness(2, 3, 2, 3);

        var label = new TextBox { Text = item.Label };
        var path = new TextBox { Text = item.Path, FontFamily = new FontFamily("Consolas"), FontSize = 11, Margin = new Thickness(0, 2, 0, 0) };
        var preview = new TextBlock { FontSize = 11, Margin = new Thickness(6, 3, 0, 0), TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 220 };
        _previews[item] = preview;
        label.TextChanged += (_, _) => item.Label = label.Text;
        path.TextChanged += (_, _) => { item.Path = path.Text.Trim(); UpdatePreview(item); };
        var pathRow = new DockPanel { Children = { Docked(preview, Dock.Right), path } };
        Cell(grid, 0, new StackPanel { Margin = new Thickness(0, 0, 6, 0), Children = { label, pathRow } });

        var format = new ComboBox { IsEditable = true, ItemsSource = Formats, Text = item.Format ?? "" };
        format.AddHandler(TextBoxBase.TextChangedEvent, new TextChangedEventHandler((_, _) =>
        {
            item.Format = string.IsNullOrWhiteSpace(format.Text) ? null : format.Text.Trim();
            UpdatePreview(item);
        }));
        Cell(grid, 1, format);

        var unit = new TextBox { Text = item.Unit ?? "" };
        unit.TextChanged += (_, _) => { item.Unit = string.IsNullOrWhiteSpace(unit.Text) ? null : unit.Text.Trim(); UpdatePreview(item); };
        Cell(grid, 2, unit);

        Cell(grid, 3, ThresholdBox(item, DataWidget.FormatThreshold(item.WarnAbove, item.WarnBelow), (a, b) => { item.WarnAbove = a; item.WarnBelow = b; }));
        Cell(grid, 4, ThresholdBox(item, DataWidget.FormatThreshold(item.CritAbove, item.CritBelow), (a, b) => { item.CritAbove = a; item.CritBelow = b; }));

        var map = new TextBox { Text = DataWidget.FormatMap(item.Map) };
        map.TextChanged += (_, _) => { item.Map = DataWidget.ParseMap(map.Text); UpdatePreview(item); };
        Cell(grid, 5, map);

        var spark = new CheckBox { IsChecked = item.Sparkline, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 3, 0, 0) };
        spark.Click += (_, _) => item.Sparkline = spark.IsChecked == true;
        Cell(grid, 6, spark);

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Top };
        buttons.Children.Add(SmallButton("↑", L.T("Nach oben", "Move up"), index > 0, () => Move(index, -1)));
        buttons.Children.Add(SmallButton("↓", L.T("Nach unten", "Move down"), index < _items.Count - 1, () => Move(index, 1)));
        buttons.Children.Add(SmallButton("✕", L.T("Entfernen", "Remove"), true, () => { _items.RemoveAt(index); RebuildItems(); RebuildLeaves(); }));
        Cell(grid, 7, buttons);
        return grid;
    }

    private static void Cell(Grid grid, int column, FrameworkElement element)
    {
        if (column is >= 1 and <= 5) { element.Margin = new Thickness(0, 0, 6, 0); element.VerticalAlignment = VerticalAlignment.Top; }
        Grid.SetColumn(element, column);
        grid.Children.Add(element);
    }

    private TextBox ThresholdBox(DataItemConfig item, string text, Action<double?, double?> apply)
    {
        var box = new TextBox { Text = text, ToolTip = L.T("z. B. „> 80“ (darüber) oder „< 1“ (darunter); leer = aus", "e.g. “> 80” (above) or “< 1” (below); empty = off") };
        box.TextChanged += (_, _) =>
        {
            var ok = DataWidget.TryParseThreshold(box.Text, out var above, out var below);
            box.BorderBrush = ok ? SystemColors.ControlDarkBrush : Brushes.Firebrick;
            if (ok) { apply(above, below); UpdatePreview(item); }
        };
        return box;
    }

    private static Button SmallButton(string text, string tip, bool enabled, Action click)
    {
        var button = new Button { Content = text, ToolTip = tip, IsEnabled = enabled, Width = 24, Margin = new Thickness(0, 0, 3, 0) };
        button.Click += (_, _) => click();
        return button;
    }

    private void Move(int index, int delta)
    {
        (_items[index], _items[index + delta]) = (_items[index + delta], _items[index]);
        RebuildItems();
    }

    private void UpdatePreviews()
    {
        foreach (var item in _items) UpdatePreview(item);
    }

    private void UpdatePreview(DataItemConfig item)
    {
        if (!_previews.TryGetValue(item, out var preview)) return;
        if (_data is null) { preview.Text = ""; return; }
        var row = DataWidget.Evaluate(_data, item);
        preview.Text = "→ " + row.Value;
        preview.Foreground = row.Level switch
        {
            StatusLevel.Ok => Brushes.SeaGreen,
            StatusLevel.Warning => Brushes.DarkGoldenrod,
            StatusLevel.Critical => Brushes.Firebrick,
            _ => row.Detail is null ? Brushes.DimGray : Brushes.DarkGoldenrod,
        };
        preview.ToolTip = row.Detail;
    }

    // --- save --------------------------------------------------------------------------------------------

    private void Save()
    {
        var config = RequestConfig();
        config.IntervalSeconds = int.TryParse(_interval.Text.Trim(), out var seconds) ? Math.Clamp(seconds, 10, 86400) : 60;
        config.Secret = _secret.Password.Length > 0 ? _secret.Password.Trim() : _config.Secret; // encrypted by Paddock on save
        config.Items = _items.Where(i => i.Path.Length > 0).ToList();
        if (!config.AllowSelfSigned) config.CertFingerprint = "";

        var result = (JsonObject)_original.DeepClone();
        foreach (var (name, value) in WidgetSettings.Write(config)) result[name] = value?.DeepClone();
        Result = result;
        DialogResult = true;
    }
}
