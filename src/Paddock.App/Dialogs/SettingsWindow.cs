using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Paddock.Core.Model;

namespace Paddock.App.Dialogs;

/// <summary>What the settings page "Plugins" can do; the work itself is done by the controller.</summary>
/// <param name="Install">Asks for a file and installs it; returns the plugin's id, or null if nothing was installed.</param>
internal sealed record PluginPage(Func<IReadOnlyList<PluginRow>> Rows, Func<Window, string?> Install, Func<Paddock.Core.Plugins.PluginEntry, Window, bool> Remove);

/// <summary>
/// All app settings in one window, so nobody has to edit config.json for them. Edits a copy; the caller
/// applies the result on "Übernehmen". Colours keep their own editor (live preview), reachable from here.
/// </summary>
internal sealed class SettingsWindow : Window
{
    private readonly AppSettings _s;
    private readonly Func<Task<string>> _checkUpdates;
    private readonly PluginPage _plugins;

    public bool Autostart { get; private set; }

    public SettingsWindow(AppSettings settings, bool autostart, int desktopIconSize, Func<Task<string>> checkUpdates,
        Action editAppearance, Action editConfigFile, Action openDataFolder, PluginPage plugins, bool showPlugins = false)
    {
        _s = settings;
        _checkUpdates = checkUpdates;
        _plugins = plugins;
        Autostart = autostart;

        Title = L.T("Paddock – Einstellungen", "Paddock – Settings");
        Width = 560;
        Height = 500; // fixed, so switching tabs doesn't make the window jump
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Topmost = true;

        var pluginTab = Tab("Plugins", Plugins());
        var tabs = new TabControl
        {
            Items =
            {
                Tab(L.T("Allgemein", "General"), General()),
                Tab(L.T("Darstellung", "Appearance"), Appearance(desktopIconSize, editAppearance)),
                Tab(L.T("Tastenkürzel", "Hotkeys"), Hotkeys()),
                Tab(L.T("Gaming-Modus", "Gaming mode"), Gaming()),
                pluginTab,
                Tab(L.T("Erweitert", "Advanced"), Advanced(editConfigFile, openDataFolder)),
            },
        };

        if (showPlugins) tabs.SelectedItem = pluginTab;

        var ok = new Button { Content = L.T("Übernehmen", "Apply"), IsDefault = true, MinWidth = 100, Margin = new Thickness(0, 0, 8, 0) };
        var cancel = new Button { Content = L.T("Abbrechen", "Cancel"), IsCancel = true, MinWidth = 90 };
        ok.Click += (_, _) => { if (Validate()) DialogResult = true; };
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 12, 0, 0), Children = { ok, cancel } };

        var root = new DockPanel { Margin = new Thickness(12) };
        DockPanel.SetDock(buttons, Dock.Bottom);
        root.Children.Add(buttons);
        root.Children.Add(tabs);
        Content = root;
    }

    // --- tabs ---------------------------------------------------------------------------------------------

    private UIElement General()
    {
        var updateStatus = Hint("");
        var checkNow = new Button { Content = L.T("Jetzt prüfen", "Check now"), Padding = new Thickness(10, 2, 10, 2), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(22, 4, 0, 0) };
        checkNow.Click += async (_, _) =>
        {
            checkNow.IsEnabled = false;
            updateStatus.Text = L.T("Frage GitHub …", "Asking GitHub …");
            updateStatus.Text = await _checkUpdates();
            checkNow.IsEnabled = true;
        };
        return Page(
            Labeled("Sprache / Language", Choice(
                [(L.T("Automatisch (wie Windows)", "Automatic (same as Windows)"), (int)UiLanguage.Auto), ("Deutsch", (int)UiLanguage.German), ("English", (int)UiLanguage.English)],
                () => (int)_s.Language, v => _s.Language = (UiLanguage)v)),
            Check(L.T("Mit Windows starten", "Start with Windows"), () => Autostart, v => Autostart = v),
            Check(L.T("Explorer-Desktopsymbole ausblenden", "Hide Explorer's desktop icons"), () => _s.HideDesktopIcons, v => _s.HideDesktopIcons = v,
                L.T("Paddock zeigt die Symbole selbst an. Beim Beenden werden die Explorer-Symbole wieder eingeblendet.",
                    "Paddock shows the icons itself. Explorer's icons come back when you exit Paddock.")),
            Check(L.T("Doppelklick auf den Desktop blendet Paddocks aus", "Double-click on the desktop hides the paddocks"), () => _s.QuickHideOnDoubleClick, v => _s.QuickHideOnDoubleClick = v),
            Check(L.T("Mit gedrückter rechter Maustaste ein Paddock aufziehen", "Draw a new paddock with the right mouse button held down"), () => _s.RightDragCreatesPaddock, v => _s.RightDragCreatesPaddock = v),
            Check(L.T("Eingerollte Paddocks beim Darüberfahren aufklappen", "Unroll rolled-up paddocks when the mouse is over them"), () => _s.RollupOnHover, v => _s.RollupOnHover = v),
            Section("Updates"),
            Check(L.T("Einmal täglich nach neuen Versionen suchen", "Look for new versions once a day"), () => _s.CheckForUpdates, v => _s.CheckForUpdates = v,
                L.T(
                    "Fragt nur die Release-Seite auf GitHub ab und zeigt einen Hinweis im Tray-Menü. Es wird nichts heruntergeladen " +
                    "oder installiert, und außer der Anfrage selbst wird nichts gesendet.",
                    "Only asks the release page on GitHub and shows a note in the tray menu. Nothing is downloaded " +
                    "or installed, and nothing is sent except the request itself.")),
            checkNow,
            updateStatus);
    }

    private UIElement Appearance(int desktopIconSize, Action editAppearance)
    {
        var sizes = new List<(string Label, int Value)>
        {
            (L.T($"Wie der Desktop ({desktopIconSize} px)", $"Same as the desktop ({desktopIconSize} px)"), 0), (L.T("Klein (32 px)", "Small (32 px)"), 32), (L.T("Mittel (48 px)", "Medium (48 px)"), 48),
            (L.T("Groß (64 px)", "Large (64 px)"), 64), (L.T("Sehr groß (96 px)", "Very large (96 px)"), 96), (L.T("Riesig (128 px)", "Huge (128 px)"), 128),
        };
        if (sizes.All(s => s.Value != _s.IconSize)) sizes.Add((L.T($"Eigene ({_s.IconSize} px)", $"Custom ({_s.IconSize} px)"), _s.IconSize));
        var grids = new List<(string Label, int Value)> { (L.T("Aus", "Off"), 1), (L.T("Fein (4 px)", "Fine (4 px)"), 4), ("Normal (8 px)", 8), (L.T("Grob (16 px)", "Coarse (16 px)"), 16), (L.T("Sehr grob (32 px)", "Very coarse (32 px)"), 32) };
        if (grids.All(g => g.Value != _s.SnapGrid)) grids.Add((L.T($"Eigenes ({_s.SnapGrid} px)", $"Custom ({_s.SnapGrid} px)"), _s.SnapGrid));

        var colors = new Button { Content = L.T("Farben, Ecken und Hell/Dunkel …", "Colors, corners and light/dark …"), Padding = new Thickness(10, 3, 10, 3), HorizontalAlignment = HorizontalAlignment.Left };
        colors.Click += (_, _) => editAppearance();
        return Page(
            Labeled(L.T("Symbolgröße", "Icon size"), Choice(sizes, () => _s.IconSize, v => _s.IconSize = v)),
            Hint(L.T("Einzelne Paddocks können eine eigene Größe haben: Strg + Mausrad über dem Paddock.",
                "Each paddock can have its own size: Ctrl + mouse wheel over the paddock.")),
            Labeled(L.T("Einrasten beim Verschieben", "Snap while moving"), Choice(grids, () => _s.SnapGrid, v => _s.SnapGrid = v)),
            Hint(L.T("Alt beim Ziehen gedrückt halten schaltet das Einrasten vorübergehend aus.",
                "Hold Alt while dragging to switch snapping off for a moment.")),
            Section(L.T("Abstände", "Distances")),
            Labeled(L.T("Zum Bildschirmrand (px)", "To the screen edge (px)"), Number(_s.ScreenMargin, 0, 200, v => _s.ScreenMargin = v)),
            Hint(L.T("Paddocks bleiben beim Ziehen innerhalb dieses Rands. Bestehende Paddocks rücken beim Übernehmen nach innen.",
                "Paddocks stay inside this margin while you drag them. Existing paddocks move inwards when you apply.")),
            Labeled(L.T("Zwischen Paddocks (px)", "Between paddocks (px)"), Number(_s.PaddockSpacing, 0, 200, v => _s.PaddockSpacing = v)),
            Hint(L.T("Paddocks rasten beim Ziehen in diesem Abstand nebeneinander ein. Bestehende Paddocks bleiben, wo sie sind.",
                "Paddocks snap next to each other at this distance while you drag them. Existing paddocks stay where they are.")),
            Section(L.T("Farben", "Colors")),
            colors,
            Hint(L.T("Änderungen an den Farben sind sofort sichtbar und gelten unabhängig von „Übernehmen“.",
                "Color changes are visible immediately and do not depend on “Apply”.")));
    }

    private UIElement Hotkeys() => Page(
        Hint(L.T(
            "In das Feld klicken und die neue Tastenkombination drücken (mit Strg, Alt, Umschalt oder Win). " +
            "Entf oder Rücktaste entfernt das Tastenkürzel.",
            "Click the field and press the new key combination (with Ctrl, Alt, Shift or Win). " +
            "Del or Backspace removes the hotkey.")),
        Labeled(L.T("Suchen", "Search"), new HotkeyBox(_s.SearchHotkey, v => _s.SearchHotkey = v)),
        Labeled(L.T("Paddocks aus-/einblenden", "Hide/show paddocks"), new HotkeyBox(_s.QuickHideHotkey, v => _s.QuickHideHotkey = v)),
        Hint(L.T("Tastenkürzel für Profile werden im jeweiligen Profil festgelegt.", "Hotkeys for profiles are set in the profile itself.")));

    private UIElement Gaming()
    {
        var gm = _s.GamingMode;
        var hide = Check(L.T("Paddocks ausblenden", "Hide paddocks"), () => gm.HidePaddocks, v => gm.HidePaddocks = v,
            L.T("Außer ein Profil ist für „beim Spielen“ eingerichtet – dann gilt dieses.",
                "Unless a profile is set up for “while gaming” – then that one is used."));
        var pause = Check(L.T("Widgets pausieren (keine Abfragen, keine Animationen)", "Pause widgets (no requests, no animations)"), () => gm.PauseWidgets, v => gm.PauseWidgets = v);
        void Sync() => hide.IsEnabled = pause.IsEnabled = gm.Enabled;
        var enabled = Check(L.T("Vollbild-Spiele und Präsentationen erkennen", "Detect full-screen games and presentations"), () => gm.Enabled, v => { gm.Enabled = v; Sync(); });
        Sync();
        return Page(enabled, Indented(hide), Indented(pause));
    }

    /// <summary>Switches take effect on "Übernehmen" like everything else; installing and removing happen at once.</summary>
    private UIElement Plugins()
    {
        var list = new StackPanel();
        void Rebuild()
        {
            list.Children.Clear();
            foreach (var row in _plugins.Rows())
            {
                var id = row.Entry.Id;
                var active = _s.Plugins.TryGetValue(id, out var on) ? on && row.Entry.Problem is null : row.Active;
                var notes = new List<string>();
                if (row.Paddocks.Count > 0) notes.Add(L.T($"Benutzt von: {string.Join(", ", row.Paddocks)}", $"Used by: {string.Join(", ", row.Paddocks)}"));
                if (!row.Entry.Bundled) notes.Add(L.T("Selbst installiert", "Installed by you"));

                var text = new StackPanel { Children = { new TextBlock { Text = row.Entry.Manifest is { } m ? $"{m.Name} {m.Version}" : row.Entry.Name } } };
                if (row.Entry.Manifest?.Description is { Length: > 0 } description) text.Children.Add(Small(description, Brushes.Gray));
                if (notes.Count > 0) text.Children.Add(Small(string.Join(" · ", notes), Brushes.Gray));
                if (row.Problem is not null) text.Children.Add(Small(row.Problem, Brushes.Firebrick));
                var box = new CheckBox { Content = text, IsChecked = active, IsEnabled = row.Entry.Problem is null, Margin = new Thickness(0, 3, 0, 5) };
                box.Click += (_, _) => _s.Plugins[id] = box.IsChecked == true;

                var line = new DockPanel();
                if (!row.Entry.Bundled)
                {
                    var remove = new Button { Content = L.T("Entfernen …", "Remove …"), Padding = new Thickness(8, 1, 8, 1), Margin = new Thickness(8, 3, 6, 0), VerticalAlignment = VerticalAlignment.Top };
                    remove.Click += (_, _) => { if (_plugins.Remove(row.Entry, this)) { _s.Plugins.Remove(id); Rebuild(); } };
                    DockPanel.SetDock(remove, Dock.Right);
                    line.Children.Add(remove);
                }
                line.Children.Add(box);
                list.Children.Add(line);
            }
            if (list.Children.Count == 0) list.Children.Add(Hint(L.T("Keine Plugins gefunden. Die mitgelieferten liegen im Ordner „plugins“ neben Paddock.exe.",
                "No plugins found. The ones that come with Paddock are in the folder “plugins” next to Paddock.exe.")));
        }
        Rebuild();

        var install = new Button { Content = L.T("Plugin installieren …", "Install plugin …"), Padding = new Thickness(10, 3, 10, 3), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 10, 0, 0) };
        install.Click += (_, _) =>
        {
            if (_plugins.Install(this) is not { } id) return;
            _s.Plugins[id] = true;
            Rebuild();
        };
        var page = new DockPanel();
        var intro = Hint(L.T("Widgets für Paddocks. Ausgeschaltete Plugins werden gar nicht erst geladen. Ein neues Widget legst du danach über das Tray-Menü → Neues Widget an.",
            "Widgets for paddocks. Plugins that are switched off are not even loaded. To add a widget: tray menu → New widget."));
        DockPanel.SetDock(intro, Dock.Top);
        DockPanel.SetDock(install, Dock.Bottom);
        page.Children.Add(intro);
        page.Children.Add(install);
        page.Children.Add(new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = list });
        return page;
    }

    private static TextBlock Small(string text, Brush brush) =>
        new() { Text = text, FontSize = 11, Foreground = brush, TextWrapping = TextWrapping.Wrap };

    private UIElement Advanced(Action editConfigFile, Action openDataFolder)
    {
        var desktop = new RadioButton { Content = L.T("Auf dem Desktop (empfohlen)", "On the desktop (recommended)"), IsChecked = _s.AttachMode == AttachMode.Desktop, Margin = new Thickness(0, 2, 0, 2) };
        var bottom = new RadioButton { Content = L.T("Als unterstes Fenster (Ausweichmodus, falls Paddocks verschwinden)", "As the bottommost window (fallback if paddocks disappear)"), IsChecked = _s.AttachMode == AttachMode.BottomMost, Margin = new Thickness(0, 2, 0, 2) };
        desktop.Checked += (_, _) => _s.AttachMode = AttachMode.Desktop;
        bottom.Checked += (_, _) => _s.AttachMode = AttachMode.BottomMost;

        var config = new Button { Content = L.T("Konfigurationsdatei bearbeiten", "Edit configuration file"), Padding = new Thickness(10, 3, 10, 3), Margin = new Thickness(0, 0, 8, 0) };
        var folder = new Button { Content = L.T("Datenordner öffnen", "Open data folder"), Padding = new Thickness(10, 3, 10, 3) };
        config.Click += (_, _) => editConfigFile();
        folder.Click += (_, _) => openDataFolder();
        return Page(
            Section(L.T("Anbindung an den Desktop", "Connection to the desktop")),
            desktop, bottom,
            Section(L.T("Sicherungen und Aufräumen", "Backups and cleanup")),
            Labeled(L.T("Automatische Backups behalten", "Automatic backups to keep"), Number(_s.BackupCount, 1, 500, v => _s.BackupCount = v)),
            Labeled(L.T("Aufräum-Regeln prüfen alle (Minuten)", "Check cleanup rules every (minutes)"), Number(_s.CleanupIntervalMinutes, 5, 1440, v => _s.CleanupIntervalMinutes = v)),
            Section(L.T("Dateien", "Files")),
            new StackPanel { Orientation = Orientation.Horizontal, Children = { config, folder } },
            Hint(L.T("Für Regeln, Profile mit Zeitplan und alles, was es hier (noch) nicht gibt. Änderungen an der Datei übernimmt Paddock sofort.",
                "For rules, profiles with a schedule and everything that is not (yet) available here. Paddock applies changes to the file immediately.")),
            Section(L.T("Fehlersuche", "Troubleshooting")),
            Check(L.T("Fensterreihenfolge protokollieren", "Log the window order"), () => _s.LogWindowOrder, v => _s.LogWindowOrder = v,
                L.T("Falls Paddocks vor offenen Fenstern liegen: einschalten, Fehler abwarten, dann paddock.log aus dem Datenordner melden. Enthält Fensterklassen, aber keine Fenstertitel.",
                    "If paddocks appear in front of open windows: switch on, wait for it to happen, then report paddock.log from the data folder. Contains window classes, but no window titles.")));
    }

    // --- building blocks ---------------------------------------------------------------------------------------

    private static TabItem Tab(string header, UIElement content) =>
        new()
        {
            Header = header,
            Content = new Border
            {
                Padding = new Thickness(14, 12, 14, 14),
                Child = content is StackPanel ? new ScrollViewer { Content = content, VerticalScrollBarVisibility = ScrollBarVisibility.Auto } : content,
            },
        };

    private static StackPanel Page(params UIElement[] children)
    {
        var panel = new StackPanel();
        foreach (var child in children) panel.Children.Add(child);
        return panel;
    }

    private static TextBlock Section(string text) =>
        new() { Text = text, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 14, 0, 6) };

    private static TextBlock Hint(string text) =>
        new() { Text = text, FontSize = 11, Foreground = Brushes.Gray, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) };

    private static UIElement Indented(UIElement element)
    {
        if (element is FrameworkElement fe) fe.Margin = new Thickness(22, fe.Margin.Top, 0, fe.Margin.Bottom);
        return element;
    }

    private static CheckBox Check(string label, Func<bool> get, Action<bool> set, string? hint = null)
    {
        var box = new CheckBox { IsChecked = get(), Margin = new Thickness(0, 3, 0, 5) };
        box.Content = hint is null
            ? label
            : new StackPanel { Children = { new TextBlock { Text = label }, new TextBlock { Text = hint, FontSize = 11, Foreground = Brushes.Gray, TextWrapping = TextWrapping.Wrap, MaxWidth = 460 } } };
        box.Click += (_, _) => set(box.IsChecked == true);
        return box;
    }

    private static UIElement Labeled(string label, FrameworkElement control)
    {
        var grid = new Grid { Margin = new Thickness(0, 3, 0, 5) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(220) });
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.Children.Add(new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap });
        Grid.SetColumn(control, 1);
        grid.Children.Add(control);
        return grid;
    }

    private static ComboBox Choice(List<(string Label, int Value)> options, Func<int> get, Action<int> set)
    {
        var box = new ComboBox { ItemsSource = options.Select(o => o.Label).ToList(), SelectedIndex = options.FindIndex(o => o.Value == get()) };
        box.SelectionChanged += (_, _) => { if (box.SelectedIndex >= 0) set(options[box.SelectedIndex].Value); };
        return box;
    }

    private static TextBox Number(int value, int min, int max, Action<int> set)
    {
        var box = new TextBox { Text = value.ToString(), Width = 70, HorizontalAlignment = HorizontalAlignment.Left, ToolTip = L.T($"{min} bis {max}", $"{min} to {max}") };
        box.TextChanged += (_, _) =>
        {
            var ok = int.TryParse(box.Text.Trim(), out var v) && v >= min && v <= max;
            box.BorderBrush = ok ? SystemColors.ControlDarkBrush : Brushes.Firebrick;
            box.Tag = ok ? null : L.T($"Bitte eine Zahl von {min} bis {max} eintragen.", $"Please enter a number from {min} to {max}.");
            if (ok) set(v);
        };
        return box;
    }

    private bool Validate()
    {
        if (!string.IsNullOrEmpty(_s.SearchHotkey) && string.Equals(_s.SearchHotkey, _s.QuickHideHotkey, StringComparison.OrdinalIgnoreCase))
        {
            MessageBox.Show(this, L.T("Suchen und Aus-/Einblenden haben dasselbe Tastenkürzel.", "Search and hide/show have the same hotkey."), L.T("Einstellungen", "Settings"), MessageBoxButton.OK, MessageBoxImage.Warning);
            return false;
        }
        if (FindInvalidNumber(this) is { } message)
        {
            MessageBox.Show(this, message, L.T("Einstellungen", "Settings"), MessageBoxButton.OK, MessageBoxImage.Warning);
            return false;
        }
        return true;
    }

    /// <summary>Number boxes keep their error in Tag; tabs that were never opened still have valid start values.</summary>
    private static string? FindInvalidNumber(DependencyObject parent)
    {
        foreach (var child in LogicalTreeHelper.GetChildren(parent).OfType<DependencyObject>())
        {
            if (child is TextBox { Tag: string error }) return error;
            if (FindInvalidNumber(child) is { } found) return found;
        }
        return null;
    }

    /// <summary>Records a key combination ("Ctrl+Alt+F") instead of accepting typed text.</summary>
    private sealed class HotkeyBox : TextBox
    {
        private readonly Action<string> _set;

        public HotkeyBox(string value, Action<string> set)
        {
            _set = set;
            Text = Display(value);
            IsReadOnly = true;
            IsReadOnlyCaretVisible = false;
            Width = 200;
            HorizontalAlignment = HorizontalAlignment.Left;
            Cursor = Cursors.Hand;
        }

        protected override void OnPreviewKeyDown(KeyEventArgs e)
        {
            e.Handled = true;
            var key = e.Key == Key.System ? e.SystemKey : e.Key;
            if (key is Key.Back or Key.Delete && Keyboard.Modifiers == ModifierKeys.None)
            {
                Text = "(keins)";
                _set("");
                return;
            }
            if (key is Key.Tab && Keyboard.Modifiers is ModifierKeys.None or ModifierKeys.Shift) { e.Handled = false; return; } // keep keyboard navigation
            if (key is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin)
                return; // wait for the actual key
            var parts = new List<string>();
            var mods = Keyboard.Modifiers;
            if (mods.HasFlag(ModifierKeys.Control)) parts.Add("Ctrl");
            if (mods.HasFlag(ModifierKeys.Alt)) parts.Add("Alt");
            if (mods.HasFlag(ModifierKeys.Shift)) parts.Add("Shift");
            if (mods.HasFlag(ModifierKeys.Windows)) parts.Add("Win");
            if (parts.Count == 0 || (parts.Count == 1 && parts[0] == "Shift"))
            {
                Text = L.T("Bitte mit Strg, Alt oder Win kombinieren", "Please combine with Ctrl, Alt or Win");
                return;
            }
            parts.Add(key is >= Key.D0 and <= Key.D9 ? ((int)(key - Key.D0)).ToString() : key.ToString());
            var combo = string.Join("+", parts);
            Text = combo;
            _set(combo);
        }

        private static string Display(string value) => string.IsNullOrWhiteSpace(value) ? L.T("(keins)", "(none)") : value;
    }
}
