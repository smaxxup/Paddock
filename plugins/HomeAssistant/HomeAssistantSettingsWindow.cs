using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Paddock.Plugins;

namespace Paddock.Widgets;

/// <summary>
/// Settings for the Home Assistant widget: address, token and an entity picker that loads everything from
/// Home Assistant, grouped by area and searchable.
/// </summary>
internal sealed class HomeAssistantSettingsWindow : Window
{
    private const int MaxListed = 400; // keeps the list fast in large installations; search narrows it down

    private readonly JsonObject _original;
    private readonly HomeAssistantConfig _config;
    private readonly TextBox _url = new() { Margin = new Thickness(0, 2, 0, 8) };
    private readonly PasswordBox _token = new() { Margin = new Thickness(0, 2, 0, 2) };
    private readonly TextBlock _tokenHint = new() { FontSize = 11, Foreground = Brushes.Gray, Margin = new Thickness(0, 0, 0, 8), TextWrapping = TextWrapping.Wrap };
    private readonly Button _connect = new() { Content = L.T("Verbinden und Entitäten laden", "Connect and load entities"), Padding = new Thickness(10, 3, 10, 3), HorizontalAlignment = HorizontalAlignment.Left };
    private readonly TextBlock _status = new() { Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap };
    private readonly TextBox _search = new() { MinWidth = 220 };
    private readonly CheckBox _onlySelected = new() { Content = L.T("Nur ausgewählte", "Selected only"), Margin = new Thickness(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
    private readonly CheckBox _showInternal = new() { Content = L.T("Technische Entitäten", "Technical entities"), Margin = new Thickness(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, ToolTip = L.T("Diagnose-, Konfigurations-, ausgeblendete und deaktivierte Entitäten", "Diagnostic, configuration, hidden and disabled entities") };
    private readonly StackPanel _list = new();
    private readonly CheckBox _groupByArea = new() { Content = L.T("Im Widget nach Bereich gruppieren", "Group by area in the widget"), VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock _count = new() { Foreground = Brushes.Gray, Margin = new Thickness(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
    private readonly List<string> _selected;
    private List<HaEntity> _entities = [];
    private HaAreas _areas = HaAreas.Empty;

    public JsonObject? Result { get; private set; }

    public HomeAssistantSettingsWindow(JsonObject current)
    {
        _original = current;
        _config = WidgetSettings.Read<HomeAssistantConfig>(current);
        _selected = [.. _config.Entities];

        Title = L.T("Home Assistant – Einstellungen", "Home Assistant – Settings");
        Width = 640;
        Height = 720;
        MinWidth = 480;
        MinHeight = 420;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Topmost = true;

        _url.Text = _config.Url;
        _tokenHint.Text = string.IsNullOrEmpty(_config.Token)
            ? L.T(
                "In Home Assistant unten links auf deinen Namen klicken → Reiter „Sicherheit“ → ganz unten „Langlebige Zugriffstokens“ → " +
                "„Token erstellen“ (direkt: <Adresse>/profile/security). Wird verschlüsselt gespeichert.",
                "In Home Assistant, click your name at the bottom left → tab “Security” → “Long-lived access tokens” at the very bottom → " +
                "“Create token” (directly: <address>/profile/security). Stored encrypted.")
            : L.T("Ein Token ist gespeichert (verschlüsselt). Leer lassen, um ihn zu behalten.",
                "A token is stored (encrypted). Leave empty to keep it.");
        _groupByArea.IsChecked = _config.GroupByArea;

        _connect.Click += async (_, _) => await LoadAsync();
        _search.TextChanged += (_, _) => Rebuild();
        _onlySelected.Click += (_, _) => Rebuild();
        _showInternal.Click += (_, _) => Rebuild();

        var save = new Button { Content = L.T("Speichern", "Save"), IsDefault = true, MinWidth = 90, Margin = new Thickness(0, 0, 8, 0) };
        var cancel = new Button { Content = L.T("Abbrechen", "Cancel"), IsCancel = true, MinWidth = 90 };
        save.Click += (_, _) => Save();

        var root = new DockPanel { Margin = new Thickness(14) };
        var top = new StackPanel
        {
            Children =
            {
                new TextBlock { Text = L.T("Adresse (z. B. http://homeassistant.local:8123)", "Address (e.g. http://homeassistant.local:8123)") }, _url,
                new TextBlock { Text = L.T("Langlebiger Zugriffstoken", "Long-lived access token") }, _token, _tokenHint,
                new DockPanel { Margin = new Thickness(0, 0, 0, 10), Children = { _connect, _status } },
                new DockPanel { Margin = new Thickness(0, 0, 0, 6), Children = { new TextBlock { Text = L.T("Suchen:", "Search:"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) }, _search, _onlySelected, _showInternal } },
            },
        };
        var bottom = new DockPanel
        {
            Margin = new Thickness(0, 10, 0, 0),
            Children =
            {
                new StackPanel { Orientation = Orientation.Horizontal, Children = { _groupByArea, _count } },
                new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Children = { save, cancel } },
            },
        };
        DockPanel.SetDock(top, Dock.Top);
        DockPanel.SetDock(bottom, Dock.Bottom);
        root.Children.Add(top);
        root.Children.Add(bottom);
        root.Children.Add(new Border
        {
            BorderBrush = Brushes.LightGray,
            BorderThickness = new Thickness(1),
            Child = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = _list, Padding = new Thickness(6) },
        });
        Content = root;

        Rebuild();
        // With address and token already saved, load the list right away.
        Loaded += async (_, _) => { if (!string.IsNullOrWhiteSpace(_config.Url) && !string.IsNullOrEmpty(_config.Token)) await LoadAsync(); };
    }

    private string? CurrentToken() =>
        _token.Password.Length > 0 ? _token.Password.Trim() : WidgetSettings.Unprotect(_config.Token);

    private async Task LoadAsync()
    {
        if (CurrentToken() is not { Length: > 0 } token)
        {
            _status.Text = L.T("Bitte den Token eintragen.", "Please enter the token.");
            return;
        }
        _connect.IsEnabled = false;
        _status.Foreground = Brushes.Gray;
        _status.Text = L.T("Verbinde …", "Connecting …");
        try
        {
            await using var client = await HomeAssistantClient.ConnectAsync(_url.Text, token, CancellationToken.None);
            _entities = HomeAssistant.ParseStates(await client.RequestAsync("get_states"));
            try
            {
                _areas = HomeAssistant.ParseAreas(
                    await client.RequestAsync("config/area_registry/list"),
                    await client.RequestAsync("config/device_registry/list"),
                    await client.RequestAsync("config/entity_registry/list"));
            }
            catch (HomeAssistantException) { _areas = HaAreas.Empty; } // registries need more rights; list works without
            _status.Foreground = Brushes.SeaGreen;
            _status.Text = L.T($"Verbunden (Home Assistant {client.Version}) – {_entities.Count} Entitäten.",
                $"Connected (Home Assistant {client.Version}) – {_entities.Count} entities.");
        }
        catch (Exception ex) when (ex is HomeAssistantException or System.Net.WebSockets.WebSocketException or UriFormatException or OperationCanceledException or IOException)
        {
            _status.Foreground = Brushes.Firebrick;
            _status.Text = ex is OperationCanceledException ? L.T("Zeitüberschreitung – Adresse prüfen.", "Timeout – check the address.") : (ex.InnerException ?? ex).Message;
        }
        finally
        {
            _connect.IsEnabled = true;
        }
        Rebuild();
    }

    // --- list -------------------------------------------------------------------------------------------

    /// <summary>Order inside an area: things you operate first, then sensors, then everything else.</summary>
    private static int DomainRank(string domain) => domain switch
    {
        "light" => 0, "switch" => 1, "cover" => 2, "fan" => 3, "climate" => 4, "scene" => 5, "script" => 6,
        "sensor" => 7, "binary_sensor" => 8, "lock" => 9, _ => 10,
    };

    private void Rebuild()
    {
        _list.Children.Clear();
        var query = _search.Text.Trim();
        var known = _entities.Select(e => e.EntityId).ToHashSet();

        // Selected entities Home Assistant doesn't know (renamed/removed) – listed first so they can be unticked.
        var missing = _selected.Where(id => _entities.Count > 0 && !known.Contains(id)).ToList();
        if (missing.Count > 0)
        {
            AddHeader(L.T("Nicht gefunden", "Not found"));
            foreach (var id in missing) AddEntry(id, id, L.T("existiert nicht mehr", "no longer exists"));
        }
        if (_entities.Count == 0)
        {
            foreach (var id in _selected) AddEntry(id, id, "");
            if (_selected.Count == 0)
                _list.Children.Add(new TextBlock { Text = L.T("Adresse und Token eintragen, dann „Verbinden und Entitäten laden“.", "Enter address and token, then “Connect and load entities”."), Foreground = Brushes.Gray, Margin = new Thickness(4) });
            UpdateCount();
            return;
        }

        var visible = _entities
            .Where(e => _selected.Contains(e.EntityId) || ((_showInternal.IsChecked == true || !_areas.Internal.Contains(e.EntityId)) && _onlySelected.IsChecked != true))
            .Where(e => query.Length == 0
                        || e.Name.Contains(query, StringComparison.CurrentCultureIgnoreCase)
                        || e.EntityId.Contains(query, StringComparison.OrdinalIgnoreCase)
                        || (_areas.AreaOf(e.EntityId)?.Contains(query, StringComparison.CurrentCultureIgnoreCase) ?? false))
            .OrderBy(e => _areas.AreaOf(e.EntityId) is null)
            .ThenBy(e => _areas.AreaOf(e.EntityId), StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(e => DomainRank(e.Domain))
            .ThenBy(e => e.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();

        string? currentArea = "\0";
        foreach (var e in visible.Take(MaxListed))
        {
            var area = _areas.AreaOf(e.EntityId);
            if (area != currentArea && _areas.AreaOfEntity.Count > 0) AddHeader(area ?? L.T("Ohne Bereich", "No area"));
            currentArea = area;
            var state = HomeAssistant.FormatState(e);
            AddEntry(e.EntityId, e.Name, state.Length > 0 ? $"{e.EntityId} · {state}" : e.EntityId);
        }
        if (visible.Count > MaxListed)
            _list.Children.Add(new TextBlock { Text = L.T($"… und {visible.Count - MaxListed} weitere – Suche verfeinern.", $"… and {visible.Count - MaxListed} more – refine your search."), Foreground = Brushes.Gray, Margin = new Thickness(4, 8, 0, 0) });
        if (visible.Count == 0)
            _list.Children.Add(new TextBlock { Text = L.T("Nichts gefunden.", "Nothing found."), Foreground = Brushes.Gray, Margin = new Thickness(4) });
        UpdateCount();
    }

    private void AddHeader(string text) =>
        _list.Children.Add(new TextBlock { Text = text, FontWeight = FontWeights.SemiBold, Margin = new Thickness(2, _list.Children.Count == 0 ? 0 : 10, 0, 2) });

    private void AddEntry(string id, string name, string detail)
    {
        var box = new CheckBox
        {
            IsChecked = _selected.Contains(id),
            Margin = new Thickness(4, 2, 0, 2),
            Content = new StackPanel
            {
                Children =
                {
                    new TextBlock { Text = name },
                    new TextBlock { Text = detail, FontSize = 11, Foreground = Brushes.Gray },
                },
            },
        };
        box.Click += (_, _) =>
        {
            if (box.IsChecked == true) { if (!_selected.Contains(id)) _selected.Add(id); }
            else _selected.Remove(id);
            UpdateCount();
        };
        _list.Children.Add(box);
    }

    private void UpdateCount() => _count.Text = _selected.Count == 1 ? L.T("1 ausgewählt", "1 selected") : L.T($"{_selected.Count} ausgewählt", $"{_selected.Count} selected");

    private void Save()
    {
        var result = (JsonObject)_original.DeepClone();
        result["url"] = _url.Text.Trim();
        if (_token.Password.Length > 0) result["token"] = _token.Password.Trim(); // encrypted by Paddock on save
        result["entities"] = new JsonArray(_selected.Select(id => (JsonNode)id).ToArray());
        result["groupByArea"] = _groupByArea.IsChecked == true;
        Result = result;
        DialogResult = true;
    }
}
