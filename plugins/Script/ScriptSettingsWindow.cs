using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;
using Paddock.Plugins;

namespace Paddock.Widgets;

/// <summary>Settings of the script widget: choose a file (or type a command), try it, see what the widget will show.</summary>
internal sealed class ScriptSettingsWindow : Window
{
    private readonly JsonObject _original;
    private readonly TextBox _command = new() { Margin = new Thickness(0, 2, 0, 8), FontFamily = new FontFamily("Consolas") };
    private readonly TextBox _arguments = new() { Margin = new Thickness(0, 2, 0, 8), FontFamily = new FontFamily("Consolas"), TextWrapping = TextWrapping.Wrap };
    private readonly TextBox _interval = new() { Width = 50, Margin = new Thickness(6, 0, 6, 0) };
    private readonly TextBox _timeout = new() { Width = 50, Margin = new Thickness(6, 0, 6, 0) };
    private readonly Button _try = new() { Content = L.T("Jetzt ausprobieren", "Try it now"), Padding = new Thickness(10, 3, 10, 3) };
    private readonly TextBlock _status = new() { Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap };
    private readonly TextBox _output = new()
    {
        IsReadOnly = true,
        TextWrapping = TextWrapping.Wrap,
        FontFamily = new FontFamily("Consolas"),
        VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
        Margin = new Thickness(0, 8, 0, 0),
    };
    private readonly CancellationTokenSource _closed = new();

    public JsonObject? Result { get; private set; }

    public ScriptSettingsWindow(JsonObject current)
    {
        _original = current;
        var config = WidgetSettings.Read<ScriptWidgetConfig>(current);

        Title = L.T("Skript – Einstellungen", "Script – Settings");
        Width = 640;
        Height = 560;
        MinWidth = 480;
        MinHeight = 420;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Topmost = true;

        _command.Text = config.Command;
        _arguments.Text = config.Arguments;
        _interval.Text = config.IntervalSeconds.ToString();
        _timeout.Text = config.TimeoutSeconds.ToString();

        var choose = new Button { Content = L.T("Skript auswählen …", "Choose script …"), Padding = new Thickness(10, 3, 10, 3), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 0, 10) };
        choose.Click += (_, _) => Choose();
        _try.Click += async (_, _) => await TryAsync();
        Closed += (_, _) => _closed.Cancel(); // ends a test run

        var save = new Button { Content = L.T("Speichern", "Save"), IsDefault = true, MinWidth = 90, Margin = new Thickness(0, 0, 8, 0) };
        var cancel = new Button { Content = L.T("Abbrechen", "Cancel"), IsCancel = true, MinWidth = 90 };
        save.Click += (_, _) => Save();

        var hint = new TextBlock
        {
            Foreground = Brushes.Gray,
            FontSize = 11,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 0, 10),
            Text = L.T(
                "Das Skript läuft unsichtbar mit deinen Rechten – nur eigene oder vertrauenswürdige Skripte eintragen. Es gibt Text aus oder JSON: " +
                "{\"items\":[{\"label\":\"Backup\",\"value\":\"OK\",\"state\":\"ok\"}]}. Zugangsdaten nicht in die Argumente schreiben, sie stehen im Klartext in config.json.",
                "The script runs hidden with your rights – only enter scripts you wrote or trust. It prints text or JSON: " +
                "{\"items\":[{\"label\":\"Backup\",\"value\":\"OK\",\"state\":\"ok\"}]}. Don't put credentials into the arguments, config.json stores them as plain text."),
        };
        var times = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Margin = new Thickness(0, 0, 0, 10),
            Children = { Label(L.T("Ausführen alle", "Run every")), _interval, Label(L.T("Sekunden, abbrechen nach", "seconds, stop after")), _timeout, Label(L.T("Sekunden", "seconds")) },
        };
        DockPanel.SetDock(_try, Dock.Left);
        var top = new StackPanel
        {
            Children =
            {
                hint, choose,
                new TextBlock { Text = L.T("Programm", "Program") }, _command,
                new TextBlock { Text = L.T("Argumente", "Arguments") }, _arguments,
                times, new DockPanel { Children = { _try, _status } },
            },
        };
        var bottom = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 10, 0, 0), Children = { save, cancel } };
        DockPanel.SetDock(top, Dock.Top);
        DockPanel.SetDock(bottom, Dock.Bottom);
        Content = new DockPanel { Margin = new Thickness(14), Children = { top, bottom, _output } };
    }

    private static TextBlock Label(string text) => new() { Text = text, VerticalAlignment = VerticalAlignment.Center };

    private void Choose()
    {
        var dialog = new OpenFileDialog
        {
            Title = L.T("Skript auswählen", "Choose script"),
            Filter = L.T("Skripte und Programme", "Scripts and programs") + "|*.ps1;*.py;*.js;*.mjs;*.bat;*.cmd;*.exe|" + L.T("Alle Dateien", "All files") + "|*.*",
        };
        if (dialog.ShowDialog(this) == true) (_command.Text, _arguments.Text) = ScriptOutput.CommandFor(dialog.FileName);
    }

    private static int Number(TextBox box, int min, int max, int fallback) => int.TryParse(box.Text.Trim(), out var n) ? Math.Clamp(n, min, max) : fallback;

    private async Task TryAsync()
    {
        if (string.IsNullOrWhiteSpace(_command.Text)) return;
        _try.IsEnabled = false;
        Show(L.T("Läuft …", "Running …"), Brushes.Gray);
        _output.Text = "";
        try
        {
            var command = Environment.ExpandEnvironmentVariables(_command.Text.Trim());
            var arguments = Environment.ExpandEnvironmentVariables(_arguments.Text);
            var timeout = TimeSpan.FromSeconds(Number(_timeout, 1, 600, 20));
            var result = await Task.Run(() => ScriptRunner.RunAsync(command, arguments, timeout, _closed.Token));
            var (rows, _) = ScriptOutput.Parse(result.Output);
            _output.Text = result.Output.Trim() + (result.Errors.Trim().Length > 0 ? $"\n\n--- stderr ---\n{result.Errors.Trim()}" : "");
            if (result.ExitCode != 0) Show(L.T($"Beendet mit Fehlercode {result.ExitCode}.", $"Ended with exit code {result.ExitCode}."), Brushes.Firebrick);
            else Show(rows.Count > 0 ? L.T($"{rows.Count} Zeile(n) erkannt.", $"{rows.Count} line(s) recognised.") : L.T("Wird als Text angezeigt.", "Will be shown as text."), Brushes.SeaGreen);
        }
        catch (ScriptException ex) { Show(ex.Message, Brushes.Firebrick); }
        catch (OperationCanceledException) { } // the window was closed
        finally { _try.IsEnabled = true; }
    }

    private void Show(string text, Brush color) => (_status.Text, _status.Foreground) = (text, color);

    private void Save()
    {
        var config = new ScriptWidgetConfig
        {
            Command = _command.Text.Trim(),
            Arguments = _arguments.Text.Trim(),
            IntervalSeconds = Number(_interval, 5, 86400, 60),
            TimeoutSeconds = Number(_timeout, 1, 600, 20),
        };
        var result = (JsonObject)_original.DeepClone();
        foreach (var (name, value) in WidgetSettings.Write(config)) result[name] = value?.DeepClone();
        Result = result;
        DialogResult = true;
    }
}
