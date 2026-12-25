using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Paddock.App.Infrastructure;
using Paddock.Core.Import;

namespace Paddock.App.Dialogs;

/// <summary>Preview of another organizer's layout: pick the boxes to take over and whether existing paddocks stay.</summary>
internal sealed class OrganizerImportWindow : Window
{
    private readonly StackPanel _list = new();
    private readonly TextBlock _source = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) };
    private readonly RadioButton _add = new() { Content = L.T("Zu den vorhandenen Paddocks hinzufügen", "Add to the existing paddocks"), IsChecked = true, Margin = new Thickness(0, 2, 0, 2) };
    private readonly RadioButton _replace = new() { Content = L.T("Vorhandene Symbol- und Ordner-Paddocks ersetzen (Widgets bleiben)", "Replace existing icon and folder paddocks (widgets stay)"), Margin = new Thickness(0, 2, 0, 2) };
    private readonly Button _import = new() { Content = L.T("Importieren", "Import"), IsDefault = true, MinWidth = 100, Margin = new Thickness(0, 0, 8, 0) };
    private readonly Dictionary<int, CheckBox> _boxes = [];
    private OrganizerLayout? _layout;

    public OrganizerLayout? Layout => _layout;
    public IReadOnlyList<int> SelectedBoxes => _boxes.Where(b => b.Value.IsChecked == true).Select(b => b.Key).ToList();
    public bool ReplaceExisting => _replace.IsChecked == true;

    public OrganizerImportWindow((OrganizerLayout Layout, string Description)? found)
    {
        Title = L.T("Aus anderem Organizer importieren", "Import from another organizer");
        Width = 560;
        Height = 560;
        MinHeight = 400;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Topmost = true;

        var pick = new Button { Content = L.T("Sicherungsdatei wählen …", "Choose a backup file …"), Padding = new Thickness(8, 2, 8, 2), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 0, 10) };
        pick.Click += (_, _) => PickFile();
        var cancel = new Button { Content = L.T("Abbrechen", "Cancel"), IsCancel = true, MinWidth = 90 };
        _import.Click += (_, _) => DialogResult = true;

        var top = new StackPanel
        {
            Children =
            {
                new TextBlock
                {
                    Text = L.T(
                        "Übernimmt Titel, Position und Größe der Boxen sowie die Zuordnung der Desktop-Symbole. Das andere Programm wird nicht verändert. " +
                        "Vor dem Import legt Paddock einen Snapshot an (Sicherung → Backup wiederherstellen).",
                        "Takes over title, position and size of the boxes and which desktop icons are in them. The other program is not changed. " +
                        "Before the import Paddock creates a snapshot (Backup → Restore backup)."),
                    TextWrapping = TextWrapping.Wrap,
                    Margin = new Thickness(0, 0, 0, 8),
                },
                _source,
                pick,
            },
        };
        if (OrganizerSource.IsRunning())
            top.Children.Add(new TextBlock
            {
                Text = L.T("Der andere Organizer läuft gerade. Beende ihn nach dem Import (oder deaktiviere seinen Autostart), sonst liegen die Boxen doppelt auf dem Desktop.",
                    "The other organizer is running. Quit it after the import (or switch off its autostart), otherwise the boxes appear twice on the desktop."),
                TextWrapping = TextWrapping.Wrap,
                Foreground = Brushes.DarkGoldenrod,
                Margin = new Thickness(0, 0, 0, 10),
            });

        var bottom = new StackPanel
        {
            Children =
            {
                new StackPanel { Margin = new Thickness(0, 10, 0, 0), Children = { _add, _replace } },
                new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 12, 0, 0), Children = { _import, cancel } },
            },
        };
        var root = new DockPanel { Margin = new Thickness(14) };
        DockPanel.SetDock(top, Dock.Top);
        DockPanel.SetDock(bottom, Dock.Bottom);
        root.Children.Add(top);
        root.Children.Add(bottom);
        root.Children.Add(new Border { BorderBrush = Brushes.LightGray, BorderThickness = new Thickness(1), Child = new ScrollViewer { Content = _list, Padding = new Thickness(6), VerticalScrollBarVisibility = ScrollBarVisibility.Auto } });
        Content = root;

        ShowLayout(found);
    }

    private void ShowLayout((OrganizerLayout Layout, string Description)? found)
    {
        _layout = found?.Layout;
        _boxes.Clear();
        _list.Children.Clear();
        if (_layout is null || _layout.Boxes.Count == 0)
        {
            _source.Text = L.T("Auf diesem PC wurde keine passende Anordnung gefunden. Du kannst eine Sicherungsdatei (.xml) wählen.",
                "No matching layout was found on this PC. You can choose a backup file (.xml).");
            _list.Children.Add(new TextBlock { Text = L.T("Nichts zu importieren.", "Nothing to import."), Foreground = Brushes.Gray, Margin = new Thickness(4) });
            _import.IsEnabled = false;
            return;
        }
        _source.Text = L.T($"Gefunden: {found!.Value.Description} – {_layout.Boxes.Count} Boxen.",
            $"Found: {found!.Value.Description} – {_layout.Boxes.Count} boxes.");
        foreach (var source in _layout.Boxes.OrderBy(f => f.Rect.X).ThenBy(f => f.Rect.Y))
        {
            var count = OrganizerImport.ItemCount(_layout, source);
            var detail = source.FolderPath is { } folder ? L.T($"Ordner-Paddock: {folder}", $"Folder paddock: {folder}") : count == 1 ? L.T("1 Symbol", "1 icon") : L.T($"{count} Symbole", $"{count} icons");
            var box = new CheckBox
            {
                IsChecked = true,
                Margin = new Thickness(2, 3, 0, 3),
                Content = new StackPanel
                {
                    Children =
                    {
                        new TextBlock { Text = source.Title },
                        new TextBlock { Text = $"{detail} · {source.Rect.Width} × {source.Rect.Height} px", FontSize = 11, Foreground = Brushes.Gray },
                    },
                },
            };
            box.Click += (_, _) => _import.IsEnabled = _boxes.Values.Any(b => b.IsChecked == true);
            _boxes[source.Id] = box;
            _list.Children.Add(box);
        }
        _import.IsEnabled = true;
    }

    private void PickFile()
    {
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = L.T("Sicherungsdatei wählen", "Choose a backup file"),
            Filter = L.T("Sicherungsdatei (*.xml)|*.xml", "Backup file (*.xml)|*.xml"),
            InitialDirectory = Directory.Exists(OrganizerSource.SnapshotFolder) ? OrganizerSource.SnapshotFolder : null,
        };
        if (dialog.ShowDialog(this) != true) return;
        var layout = OrganizerSource.FromFile(dialog.FileName);
        if (layout is null || layout.Boxes.Count == 0)
        {
            MessageBox.Show(this, L.T("Die Datei enthält keine passende Anordnung.", "The file contains no matching layout."), Title, MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        ShowLayout((layout, Path.GetFileName(dialog.FileName)));
    }
}
