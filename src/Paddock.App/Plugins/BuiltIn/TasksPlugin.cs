using System.Text;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using Paddock.Core.Config;
using Paddock.Core.Files;
using Paddock.Plugins;

namespace Paddock.App.Plugins.BuiltIn;

/// <summary>To-do list stored as a plain Markdown checklist, so it can be edited anywhere else too.</summary>
internal sealed class TasksPlugin : IWidgetPlugin
{
    public string Id => "tasks";
    public string DisplayName => L.T("Aufgaben", "Tasks");
    public string Description => L.T("Aufgabenliste als Markdown-Datei (- [ ] …): abhaken, hinzufügen, erledigte aufräumen.",
        "Task list in a Markdown file (- [ ] …): tick off, add, remove finished ones.");

    public string SettingsHelp =>
        L.T(
            "file: die Markdown-Datei mit Zeilen wie \"- [ ] Aufgabe\". Sie wird angelegt, falls sie fehlt; " +
            "der restliche Inhalt bleibt unverändert, Änderungen in anderen Programmen erscheinen sofort. hideDone: erledigte ausblenden.",
            "file: the Markdown file with lines like \"- [ ] Task\". It is created if it is missing; " +
            "the rest of its content stays unchanged, changes made in other programs appear immediately. hideDone: hide finished tasks.");

    public JsonObject CreateDefaultSettings() => ConfigStore.ToSettings(new TasksConfig());

    public IWidget Create(IWidgetContext context) => new Widget(context);

    private sealed class Widget : IWidget
    {
        private readonly IWidgetContext _context;
        private readonly StackPanel _items = new();
        private readonly TextBox _input = new() { Margin = new Thickness(0, 6, 0, 0), Padding = new Thickness(4, 2, 4, 2) };
        private readonly TextBlock _hint = new() { Text = L.T("Neue Aufgabe … (Enter)", "New task … (Enter)"), Opacity = 0.45, IsHitTestVisible = false, Margin = new Thickness(7, 8, 0, 0) };
        private readonly DispatcherTimer _debounce = new() { Interval = TimeSpan.FromMilliseconds(300) };
        private FileSystemWatcher? _watcher;
        private TasksConfig _config;
        private string _path = "";

        public Widget(IWidgetContext context)
        {
            _context = context;
            _config = ConfigStore.FromSettings<TasksConfig>(context.Settings);

            var cleanup = new Button { Content = L.T("Erledigte entfernen", "Remove finished"), Margin = new Thickness(0, 6, 0, 0), Padding = new Thickness(8, 1, 8, 2), HorizontalAlignment = HorizontalAlignment.Right };
            cleanup.Click += (_, _) => Update(MarkdownTasks.RemoveDone);
            var inputHost = new Grid { Children = { _input, _hint } };
            var root = new DockPanel { Margin = new Thickness(10, 4, 10, 8) };
            var bottom = new StackPanel { Children = { inputHost, cleanup } };
            DockPanel.SetDock(bottom, Dock.Bottom);
            root.Children.Add(bottom);
            root.Children.Add(new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = _items });
            View = root;

            _input.TextChanged += (_, _) => _hint.Visibility = _input.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            _input.KeyDown += (_, e) =>
            {
                if (e.Key != Key.Enter || string.IsNullOrWhiteSpace(_input.Text)) return;
                var text = _input.Text;
                _input.Clear();
                Update(content => MarkdownTasks.Add(content, text));
                e.Handled = true;
            };
            _debounce.Tick += (_, _) => { _debounce.Stop(); Render(); };
            Open();
        }

        public FrameworkElement View { get; }

        public void ApplySettings(JsonObject settings)
        {
            _config = ConfigStore.FromSettings<TasksConfig>(settings);
            Open();
        }

        private void Open()
        {
            _watcher?.Dispose();
            _path = Core.PathExpander.Expand(_config.File);
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
                if (!File.Exists(_path)) File.WriteAllText(_path, L.T("# Aufgaben\r\n\r\n", "# Tasks\r\n\r\n"), new UTF8Encoding(false));
                _watcher = new FileSystemWatcher(Path.GetDirectoryName(_path)!, Path.GetFileName(_path))
                {
                    NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.Size | NotifyFilters.FileName,
                };
                FileSystemEventHandler changed = (_, _) => _context.Dispatcher.BeginInvoke(() => { _debounce.Stop(); _debounce.Start(); });
                _watcher.Changed += changed;
                _watcher.Created += changed;
                _watcher.Renamed += (_, _) => _context.Dispatcher.BeginInvoke(() => { _debounce.Stop(); _debounce.Start(); });
                _watcher.EnableRaisingEvents = true;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
            {
                _context.Log(L.T($"Aufgabendatei {_path}: {ex.Message}", $"Task file {_path}: {ex.Message}"));
            }
            Render();
        }

        private string Read()
        {
            // Editors often hold the file briefly while saving; retry instead of showing an empty list.
            for (var attempt = 0; ; attempt++)
            {
                try { return File.Exists(_path) ? File.ReadAllText(_path) : ""; }
                catch (IOException) when (attempt < 5) { Thread.Sleep(50); }
            }
        }

        private void Update(Func<string, string> change)
        {
            try
            {
                var before = Read();
                var after = change(before);
                if (after != before) File.WriteAllText(_path, after, new UTF8Encoding(false));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                _context.Log(L.T($"Aufgabendatei nicht speicherbar: {ex.Message}", $"Cannot save the task file: {ex.Message}"));
            }
            Render();
        }

        private void Render()
        {
            _items.Children.Clear();
            List<TaskItem> tasks;
            try { tasks = MarkdownTasks.Parse(Read()); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                _items.Children.Add(new TextBlock { Text = L.T($"Datei nicht lesbar: {ex.Message}", $"Cannot read the file: {ex.Message}"), Foreground = _context.Theme.Warning, TextWrapping = TextWrapping.Wrap });
                return;
            }
            var visible = _config.HideDone ? tasks.Where(t => !t.Done).ToList() : tasks;
            if (visible.Count == 0)
                _items.Children.Add(new TextBlock { Text = tasks.Count == 0 ? L.T("Keine Aufgaben.", "No tasks.") : L.T("Alles erledigt.", "All done."), Foreground = _context.Theme.Muted });
            foreach (var task in visible)
            {
                var box = new CheckBox
                {
                    IsChecked = task.Done,
                    Margin = new Thickness(0, 2, 0, 2),
                    Foreground = task.Done ? _context.Theme.Muted : _context.Theme.Foreground,
                    Content = new TextBlock { Text = task.Text, TextWrapping = TextWrapping.Wrap, TextDecorations = task.Done ? TextDecorations.Strikethrough : null },
                };
                var line = task.Line;
                box.Click += (_, _) => Update(content => MarkdownTasks.Toggle(content, line));
                _items.Children.Add(box);
            }
        }

        public void Dispose()
        {
            _debounce.Stop();
            _watcher?.Dispose();
        }
    }
}
