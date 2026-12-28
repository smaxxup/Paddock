using System.Windows;
using System.Windows.Threading;
using Paddock.App.Infrastructure;
using Paddock.Core.Config;

namespace Paddock.App;

public partial class App : Application
{
    private Mutex? _singleInstance;
    private AppController? _controller;
    private string? _farewell;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        var options = ParseArgs(e.Args);
        Paddock.Core.Model.UiLanguages.Apply(options.Language ?? Paddock.Core.Model.UiLanguage.Auto); // the setting follows once it is loaded
        Log.Init(options.ConfigDirectory);

        // The render test uses its own config and exits by itself, so it may run next to a normal instance and next to
        // render tests with another config.
        var mutexName = @"Local\Paddock-" + Environment.UserName + (options.RenderTestDirectory is null ? "" : "-rendertest-" + StableHash(options.ConfigDirectory));
        _singleInstance = new Mutex(true, mutexName, out var isFirst);
        if (!isFirst)
        {
            // "Paddock.exe --toggle" etc.: hand the command to the running instance (Stream Deck "Open", shortcuts, scripts).
            if (Paddock.Core.Control.ControlProtocol.FromCommandLine(e.Args) is { } command && ControlClient.Send(command) is { } error)
                Log.Warn(L.T($"Befehl {string.Join(' ', e.Args)} nicht ausgeführt: {error}", $"Command {string.Join(' ', e.Args)} not executed: {error}"));
            Shutdown();
            return;
        }

        DispatcherUnhandledException += OnUnhandled;
        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
        {
            Log.Error(L.T("Unbehandelte Ausnahme", "Unhandled exception"), args.ExceptionObject as Exception);
            _controller?.EmergencyRestore();
        };

        _controller = new AppController(options);
        _controller.NewerConfigFound += ex => EndForNewerConfig(ex, options);
        try
        {
            _controller.Start();
            if (options.RenderTestDirectory is { } renderDir)
            {
                var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(options.RenderDelaySeconds) };
                timer.Tick += (_, _) => { timer.Stop(); _controller.RenderPaddocksTo(renderDir); Shutdown(); };
                timer.Start();
            }
        }
        catch (NewerConfigException ex) { EndForNewerConfig(ex, options); }
        catch (Exception ex)
        {
            Log.Error(L.T("Start fehlgeschlagen", "Startup failed"), ex);
            _controller.EmergencyRestore();
            MessageBox.Show(L.T($"Paddock konnte nicht starten:\n{ex.Message}\n\nDetails: {Path.Combine(options.ConfigDirectory, "paddock.log")}",
                $"Paddock could not start:\n{ex.Message}\n\nDetails: {Path.Combine(options.ConfigDirectory, "paddock.log")}"),
                "Paddock", MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(1);
        }
    }

    /// <summary>The configuration belongs to a newer Paddock: end without touching it.</summary>
    private void EndForNewerConfig(NewerConfigException ex, StartupOptions options)
    {
        Log.Warn(L.T($"{ex.Message} Paddock beendet sich, die Datei bleibt unverändert.", $"{ex.Message} Paddock quits and leaves the file as it is."));
        if (options.RenderTestDirectory is null)
            _farewell = L.T(
                $"Die Einstellungen wurden mit einer neueren Paddock-Version gespeichert. Diese ältere Version kann sie nicht lesen und beendet sich. Es wurde nichts verändert.\n\nBitte die neuere Version starten. Diese hier ({typeof(App).Assembly.GetName().Version?.ToString(3)}) liegt unter:\n{Environment.ProcessPath}",
                $"The settings were saved by a newer version of Paddock. This older version cannot read them and quits. Nothing was changed.\n\nPlease start the newer version. This one ({typeof(App).Assembly.GetName().Version?.ToString(3)}) is located at:\n{Environment.ProcessPath}");
        Shutdown(1);
    }

    private static string StableHash(string text) => Convert.ToHexString(
        System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(text.ToUpperInvariant())), 0, 8);

    private void OnUnhandled(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        // Keep running for UI glitches; the desktop must never end up without icons.
        Log.Error(L.T("Fehler im UI-Thread", "Error in the UI thread"), e.Exception);
        e.Handled = true;
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _controller?.Dispose();
        _singleInstance?.Dispose();
        // Last, so that the newer Paddock can already be started while the message is open.
        if (_farewell is not null) MessageBox.Show(_farewell, "Paddock", MessageBoxButton.OK, MessageBoxImage.Information);
        base.OnExit(e);
    }

    private static StartupOptions ParseArgs(string[] args)
    {
        // A portable.txt next to the exe keeps all data beside it (USB stick, no %APPDATA%).
        var portable = File.Exists(Path.Combine(AppContext.BaseDirectory, "portable.txt"));
        string? dir = null;
        var keepIcons = false;
        var waitForDesktop = false;
        string? renderTest = null, desktop = null, downloads = null;
        var renderDelay = 5;
        Paddock.Core.Model.UiLanguage? language = null;
        for (var i = 0; i < args.Length; i++)
        {
            switch (args[i].ToLowerInvariant())
            {
                case "--desktop" when i + 1 < args.Length: desktop = Path.GetFullPath(args[++i]); break;
                case "--downloads" when i + 1 < args.Length: downloads = Path.GetFullPath(args[++i]); break;
                case "--render-delay" when i + 1 < args.Length && int.TryParse(args[i + 1], out var d): renderDelay = Math.Clamp(d, 1, 600); i++; break;
                case "--language" when i + 1 < args.Length: language = Paddock.Core.Model.UiLanguages.Parse(args[++i]); break;
                case "--config" when i + 1 < args.Length: dir = Path.GetFullPath(args[++i]); break;
                case "--portable": portable = true; break;
                case "--keep-explorer-icons": keepIcons = true; break;
                case Autostart.Argument: waitForDesktop = true; break;
                case "--render-test" when i + 1 < args.Length: renderTest = Path.GetFullPath(args[++i]); break;
            }
        }
        var ownDataFolder = dir is not null || portable;
        dir ??= portable ? Path.Combine(AppContext.BaseDirectory, "data") : ConfigStore.DefaultDirectory;
        Directory.CreateDirectory(dir);
        return new StartupOptions(dir, keepIcons, renderTest, renderDelay, desktop, downloads, waitForDesktop, language, ownDataFolder);
    }
}
