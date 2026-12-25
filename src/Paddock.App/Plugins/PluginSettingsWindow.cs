using System.Text.Json;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Paddock.App.Plugins;

/// <summary>Generic settings editor for plugins without a custom dialog: JSON with validation and help text.</summary>
internal sealed class PluginSettingsWindow : Window
{
    private static readonly JsonSerializerOptions Pretty = new() { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    private readonly TextBox _editor;
    private readonly TextBlock _error;

    public JsonObject? Result { get; private set; }

    public PluginSettingsWindow(string title, string help, JsonObject settings, IReadOnlyList<string> secretFields)
    {
        Title = title;
        Width = 720;
        Height = 560;
        MinWidth = 480;
        MinHeight = 320;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Topmost = true;

        var helpText = new TextBlock { Text = help, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) };
        if (secretFields.Count > 0)
            helpText.Text += L.T(
                $"\n\nGeheime Felder ({string.Join(", ", secretFields)}) werden beim Speichern für deinen Windows-Benutzer verschlüsselt. " +
                "Zum Ändern einfach den neuen Klartext eintragen.",
                $"\n\nSecret fields ({string.Join(", ", secretFields)}) are encrypted for your Windows user when you save. " +
                "To change one, just enter the new plain text.");
        _editor = new TextBox
        {
            Text = settings.ToJsonString(Pretty),
            AcceptsReturn = true,
            AcceptsTab = true,
            FontFamily = new FontFamily("Cascadia Mono, Consolas"),
            FontSize = 13,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
        };
        _error = new TextBlock { Foreground = Brushes.Firebrick, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0) };

        var save = new Button { Content = L.T("Speichern", "Save"), IsDefault = true, MinWidth = 90, Margin = new Thickness(0, 0, 8, 0) };
        var cancel = new Button { Content = L.T("Abbrechen", "Cancel"), IsCancel = true, MinWidth = 90 };
        save.Click += (_, _) => OnSave();

        var root = new DockPanel { Margin = new Thickness(14) };
        DockPanel.SetDock(helpText, Dock.Top);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 10, 0, 0), Children = { save, cancel } };
        DockPanel.SetDock(buttons, Dock.Bottom);
        DockPanel.SetDock(_error, Dock.Bottom);
        root.Children.Add(helpText);
        root.Children.Add(buttons);
        root.Children.Add(_error);
        root.Children.Add(_editor);
        Content = root;
    }

    private void OnSave()
    {
        try
        {
            var node = JsonNode.Parse(_editor.Text, documentOptions: new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip });
            if (node is not JsonObject obj) { _error.Text = L.T("Die Einstellungen müssen ein JSON-Objekt { … } sein.", "The settings must be a JSON object { … }."); return; }
            Result = obj;
            DialogResult = true;
        }
        catch (JsonException ex)
        {
            _error.Text = L.T($"Ungültiges JSON: {ex.Message}", $"Invalid JSON: {ex.Message}");
        }
    }
}
