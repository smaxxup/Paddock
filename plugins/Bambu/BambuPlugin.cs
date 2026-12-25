using System.Buffers;
using System.Text;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using MQTTnet;
using Paddock.Plugins;

namespace Paddock.Widgets;

/// <summary>Live status of a Bambu Lab printer over its local MQTT interface (no Bambu account or cloud).</summary>
public sealed class BambuPlugin : IWidgetPlugin
{
    public string Id => "bambu";
    public string DisplayName => "Bambu Lab";
    public string Description => L.T("Druckstatus eines Bambu-Lab-Druckers im Heimnetz: Fortschritt, Restzeit, Temperaturen, AMS.",
        "Print status of a Bambu Lab printer on your home network: progress, time left, temperatures, AMS.");
    public IReadOnlyList<string> SecretSettings => ["accessCode"];

    public string SettingsHelp =>
        L.T(
            "host: IP-Adresse des Druckers. serial: Seriennummer (Drucker → Einstellungen → Gerät, oder Bambu Studio → Gerät). " +
            "accessCode: LAN-Zugangscode (Drucker → Einstellungen → WLAN/Netzwerk; wird verschlüsselt gespeichert).\n" +
            "Paddock liest nur den Status über MQTT im Heimnetz (Port 8883) – kein Bambu-Konto, keine Cloud, es werden keine Befehle gesendet. " +
            "Die Verbindung ist verschlüsselt. Der Drucker nutzt ein selbst signiertes Zertifikat; Paddock merkt sich dessen Fingerabdruck " +
            "beim ersten Verbinden (certFingerprint) und verbindet sich danach nur noch mit genau diesem Drucker. " +
            "Nach einem Zurücksetzen des Druckers certFingerprint leeren.\n" +
            "notifyOnFinish: Hinweis, wenn ein Druck fertig ist oder fehlschlägt.",
            "host: IP address of the printer. serial: serial number (printer → Settings → Device, or Bambu Studio → Device). " +
            "accessCode: LAN access code (printer → Settings → WLAN/Network; stored encrypted).\n" +
            "Paddock only reads the status via MQTT on your home network (port 8883) – no Bambu account, no cloud, no commands are sent. " +
            "The connection is encrypted. The printer uses a self-signed certificate; Paddock remembers its fingerprint " +
            "on the first connection (certFingerprint) and from then on only connects to exactly this printer. " +
            "Clear certFingerprint after resetting the printer.\n" +
            "notifyOnFinish: notification when a print finishes or fails.");

    public JsonObject CreateDefaultSettings() => WidgetSettings.Write(new BambuConfig());

    public IWidget Create(IWidgetContext context) => new Widget(context);

    private sealed class Widget : IWidget, IWidgetValues
    {
        private readonly IWidgetContext _context;
        private readonly object _gate = new();
        private readonly JsonObject _state = [];
        private BambuConfig _config;
        private CancellationTokenSource _cts = new();
        private bool _paused;
        private string _connection = L.T("Verbinde …", "Connecting …");
        private string? _lastState;

        private readonly TextBlock _stateText = new() { FontWeight = FontWeights.SemiBold, FontSize = 15 };
        private readonly TextBlock _percent = new() { FontSize = 26, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Right };
        private readonly Grid _bar = new() { Height = 6, Margin = new Thickness(0, 4, 0, 6) };
        private readonly ColumnDefinition _done = new(), _rest = new();
        private readonly TextBlock _job = new() { TextTrimming = TextTrimming.CharacterEllipsis };
        private readonly TextBlock _timing = new() { FontSize = 12, Margin = new Thickness(0, 2, 0, 0) };
        private readonly TextBlock _temps = new() { FontSize = 12, Margin = new Thickness(0, 6, 0, 0) };
        private readonly WrapPanel _ams = new() { Margin = new Thickness(0, 8, 0, 0) };
        private readonly TextBlock _status = new() { FontSize = 10, Margin = new Thickness(0, 8, 0, 0), TextWrapping = TextWrapping.Wrap };
        private readonly Border _fill = new() { CornerRadius = new CornerRadius(3) };

        public Widget(IWidgetContext context)
        {
            _context = context;
            _config = WidgetSettings.Read<BambuConfig>(context.Settings);

            _bar.ColumnDefinitions.Add(_done);
            _bar.ColumnDefinitions.Add(_rest);
            var track = new Border { Background = context.Theme.Muted, Opacity = 0.35, CornerRadius = new CornerRadius(3) };
            Grid.SetColumnSpan(track, 2);
            _bar.Children.Add(track);
            _bar.Children.Add(_fill);

            var header = new DockPanel();
            DockPanel.SetDock(_percent, Dock.Right);
            header.Children.Add(_percent);
            header.Children.Add(new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { _stateText, _job } });
            _status.Foreground = _timing.Foreground = context.Theme.Muted;
            View = new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                Content = new StackPanel { Margin = new Thickness(12, 6, 12, 10), Children = { header, _bar, _timing, _temps, _ams, _status } },
            };
            Render();
            Start();
        }

        public FrameworkElement View { get; }

        public IReadOnlyList<WidgetValue> Values
        {
            get
            {
                BambuStatus s;
                lock (_gate) s = Bambu.Read(_state);
                var level = s.IsFailed ? WidgetLevel.Critical : s.State == "PAUSE" ? WidgetLevel.Warning : s.IsFinished ? WidgetLevel.Ok : WidgetLevel.None;
                var values = new List<WidgetValue> { new("status", "Status", s.StateLabel, level) };
                if (s.Percent is { } pct)
                    values.Add(new("progress", L.T("Fortschritt", "Progress"), $"{pct} %", level, Math.Clamp(pct, 0, 100) / 100.0));
                if (s.IsPrinting && s.RemainingMinutes is > 0 and var rest)
                    values.Add(new("remaining", L.T("Restzeit", "Time left"), Bambu.FormatRemaining(rest)));
                if (s.Nozzle is { } nozzle) values.Add(new("nozzle", L.T("Düse", "Nozzle"), $"{nozzle:0} °C"));
                if (s.Bed is { } bed) values.Add(new("bed", L.T("Bett", "Bed"), $"{bed:0} °C"));
                return values;
            }
        }

        public void ApplySettings(JsonObject settings)
        {
            _config = WidgetSettings.Read<BambuConfig>(settings);
            lock (_gate) _state.Clear();
            Start();
        }

        public void SetPaused(bool paused)
        {
            if (_paused == paused) return;
            _paused = paused;
            Start();
        }

        private void Start()
        {
            _cts.Cancel();
            _cts = new CancellationTokenSource();
            if (_paused) { SetConnection(L.T("Pausiert", "Paused")); return; }
            if (string.IsNullOrWhiteSpace(_config.Host) || string.IsNullOrWhiteSpace(_config.Serial) || string.IsNullOrWhiteSpace(_config.AccessCode))
            {
                SetConnection(L.T("Bitte host, serial und accessCode eintragen (Rechtsklick auf den Titel → Widget bearbeiten).",
                    "Please enter host, serial and accessCode (right-click the title → Edit widget)."));
                return;
            }
            var ct = _cts.Token;
            _ = Task.Run(() => RunAsync(_config, ct), ct);
        }

        /// <summary>Connects, subscribes and stays connected; reconnects with growing delays (5 s … 2 min).</summary>
        private async Task RunAsync(BambuConfig config, CancellationToken ct)
        {
            var code = _context.Unprotect(config.AccessCode) ?? "";
            var pinned = config.CertFingerprint;
            var delay = TimeSpan.FromSeconds(5);
            while (!ct.IsCancellationRequested)
            {
                using var client = new MqttClientFactory().CreateMqttClient();
                var disconnected = new TaskCompletionSource();
                client.ApplicationMessageReceivedAsync += e =>
                {
                    OnMessage(Encoding.UTF8.GetString(e.ApplicationMessage.Payload));
                    return Task.CompletedTask;
                };
                client.DisconnectedAsync += _ => { disconnected.TrySetResult(); return Task.CompletedTask; };
                string? presented = null;
                try
                {
                    SetConnection(L.T($"Verbinde mit {config.Host} …", $"Connecting to {config.Host} …"));
                    var options = new MqttClientOptionsBuilder()
                        .WithTcpServer(config.Host.Trim(), 8883)
                        .WithCredentials("bblp", code)
                        .WithClientId("paddock-" + Guid.NewGuid().ToString("N")[..8])
                        .WithTimeout(TimeSpan.FromSeconds(10))
                        .WithKeepAlivePeriod(TimeSpan.FromSeconds(30))
                        // Self-signed certificate: no CA vouches for it, so it is pinned on first use (BambuConfig.CertFingerprint).
                        // The check runs during the TLS handshake, before the access code is sent.
                        .WithTlsOptions(o => o.UseTls().WithCertificateValidationHandler(args =>
                        {
                            presented = args.Certificate.GetCertHashString(System.Security.Cryptography.HashAlgorithmName.SHA256);
                            return NetworkSafety.CheckCertificate(pinned, presented) != NetworkSafety.CertCheck.Mismatch;
                        }))
                        .Build();
                    MqttClientConnectResult result;
                    try { result = await client.ConnectAsync(options, ct); }
                    catch (Exception) when (presented is not null && NetworkSafety.CheckCertificate(pinned, presented) == NetworkSafety.CertCheck.Mismatch)
                    {
                        throw new InvalidOperationException(
                            L.T(
                                "Der Drucker meldet sich mit einem anderen Zertifikat als bisher – Verbindung abgelehnt, der Zugangscode wurde nicht gesendet. " +
                                "Wurde der Drucker zurückgesetzt, in den Einstellungen certFingerprint leeren; sonst gibt sich womöglich ein anderes Gerät als Drucker aus.",
                                "The printer presents a different certificate than before – connection refused, the access code was not sent. " +
                                "If the printer was reset, clear certFingerprint in the settings; otherwise another device may be posing as your printer."));
                    }
                    if (result.ResultCode != MqttClientConnectResultCode.Success)
                    {
                        var why = result.ResultCode is MqttClientConnectResultCode.BadUserNameOrPassword or MqttClientConnectResultCode.NotAuthorized
                            ? L.T("Anmeldung abgelehnt – LAN-Zugangscode prüfen (er ändert sich, wenn der Drucker neu eingerichtet wird).",
                                "Login refused – check the LAN access code (it changes when the printer is set up again).")
                            : L.T($"Verbindung abgelehnt ({result.ResultCode}).", $"Connection refused ({result.ResultCode}).");
                        throw new InvalidOperationException(why);
                    }
                    if (presented is not null && NetworkSafety.CheckCertificate(pinned, presented) == NetworkSafety.CertCheck.FirstUse)
                    {
                        pinned = presented;
                        PinCertificate(config, presented);
                    }
                    await client.SubscribeAsync(Bambu.ReportTopic(config.Serial), cancellationToken: ct);
                    await client.PublishStringAsync(Bambu.RequestTopic(config.Serial), Bambu.PushAll, cancellationToken: ct);
                    SetConnection(L.T($"Verbunden mit {config.Host}", $"Connected to {config.Host}"));
                    delay = TimeSpan.FromSeconds(5);

                    // Ask for the full state now and then; some models only push deltas.
                    while (!ct.IsCancellationRequested && !disconnected.Task.IsCompleted)
                    {
                        await Task.WhenAny(disconnected.Task, Task.Delay(TimeSpan.FromMinutes(5), ct));
                        if (!disconnected.Task.IsCompleted && client.IsConnected)
                            await client.PublishStringAsync(Bambu.RequestTopic(config.Serial), Bambu.PushAll, cancellationToken: ct);
                    }
                    if (ct.IsCancellationRequested) await client.TryDisconnectAsync();
                    else SetConnection(L.T("Verbindung verloren – verbinde neu …", "Connection lost – reconnecting …"));
                }
                catch (OperationCanceledException) when (ct.IsCancellationRequested)
                {
                    await client.TryDisconnectAsync();
                    return;
                }
                catch (Exception ex)
                {
                    var reason = ex is InvalidOperationException ? ex.Message : (ex.InnerException ?? ex).Message;
                    SetConnection(L.T($"Nicht erreichbar: {reason}", $"Not reachable: {reason}"));
                    _context.Log($"{config.Host}: {reason}");
                }
                try { await Task.Delay(delay, ct); } catch (OperationCanceledException) { return; }
                delay = TimeSpan.FromSeconds(Math.Min(120, delay.TotalSeconds * 2));
            }
        }

        /// <summary>Stores the fingerprint after the first successful login (the code was accepted, so it is the real printer).</summary>
        private void PinCertificate(BambuConfig config, string fingerprint) => _context.Dispatcher.BeginInvoke(() =>
        {
            if (!ReferenceEquals(config, _config)) return; // settings were edited meanwhile
            config.CertFingerprint = fingerprint;
            var settings = (JsonObject)_context.Settings.DeepClone();
            settings["certFingerprint"] = fingerprint;
            _context.SaveSettings(settings);
            _context.Log(L.T($"{config.Host}: Zertifikat gemerkt ({fingerprint[..16]}…)", $"{config.Host}: certificate remembered ({fingerprint[..16]}…)"));
        });

        private void OnMessage(string json)
        {
            JsonObject? patch;
            try { patch = JsonNode.Parse(json) as JsonObject; }
            catch (System.Text.Json.JsonException) { return; }
            if (patch is null) return;
            BambuStatus status;
            lock (_gate)
            {
                Bambu.Merge(_state, patch);
                status = Bambu.Read(_state);
            }
            _context.Dispatcher.BeginInvoke(() => { Render(status); NotifyTransition(status); });
        }

        private void NotifyTransition(BambuStatus s)
        {
            var previous = _lastState;
            _lastState = s.State;
            if (!_config.NotifyOnFinish || previous is null || previous == s.State) return;
            if (s.IsFinished) _context.Notify("Bambu Lab", L.T($"Druck fertig: {s.JobName ?? "Auftrag"}", $"Print finished: {s.JobName ?? "job"}"));
            else if (s.IsFailed && previous != "FAILED") _context.Notify("Bambu Lab", L.T($"Druck fehlgeschlagen: {s.JobName ?? "Auftrag"}{(s.ErrorCode is { } e ? $" (Fehler {e:X})" : "")}",
                $"Print failed: {s.JobName ?? "job"}{(s.ErrorCode is { } code ? $" (error {code:X})" : "")}"));
        }

        private void SetConnection(string text) => _context.Dispatcher.BeginInvoke(() =>
        {
            _connection = text;
            _status.Text = text;
        });

        private void Render(BambuStatus? status = null)
        {
            BambuStatus s;
            lock (_gate) s = status ?? Bambu.Read(_state);
            var theme = _context.Theme;
            _stateText.Text = s.StateLabel;
            _stateText.Foreground = s.IsFailed ? theme.Critical : s.State == "PAUSE" ? theme.Warning : s.IsPrinting ? theme.Accent : s.IsFinished ? theme.Ok : theme.Foreground;
            _fill.Background = s.IsFailed ? theme.Critical : s.IsFinished ? theme.Ok : theme.Accent;

            var pct = Math.Clamp(s.Percent ?? 0, 0, 100);
            _percent.Text = s.Percent is null ? "" : $"{pct} %";
            _done.Width = new GridLength(pct, GridUnitType.Star);
            _rest.Width = new GridLength(100 - pct, GridUnitType.Star);
            _bar.Visibility = s.IsPrinting || s.IsFinished ? Visibility.Visible : Visibility.Collapsed;

            _job.Text = s.JobName ?? "";
            _job.Visibility = string.IsNullOrEmpty(s.JobName) ? Visibility.Collapsed : Visibility.Visible;

            var timing = new List<string>();
            if (s.Layer is { } layer && s.TotalLayers is > 0) timing.Add(L.T($"Schicht {layer}/{s.TotalLayers}", $"Layer {layer}/{s.TotalLayers}"));
            if (s.IsPrinting && s.RemainingMinutes is { } rest && rest > 0)
                timing.Add(L.T($"Rest {Bambu.FormatRemaining(rest)} · fertig ~{DateTime.Now.AddMinutes(rest):HH:mm}",
                    $"{Bambu.FormatRemaining(rest)} left · done ~{DateTime.Now.AddMinutes(rest):HH:mm}"));
            if (s.SpeedLabel is { } speed && s.IsPrinting) timing.Add(speed);
            _timing.Text = string.Join(" · ", timing);
            _timing.Visibility = timing.Count == 0 ? Visibility.Collapsed : Visibility.Visible;

            static string T(double? value, double? target) =>
                value is null ? "–" : target is > 0 ? $"{value:0}/{target:0} °C" : $"{value:0} °C";
            var temps = L.T($"Düse {T(s.Nozzle, s.NozzleTarget)}   Bett {T(s.Bed, s.BedTarget)}",
                $"Nozzle {T(s.Nozzle, s.NozzleTarget)}   Bed {T(s.Bed, s.BedTarget)}");
            if (s.Chamber is > 0) temps += L.T($"   Kammer {s.Chamber:0} °C", $"   Chamber {s.Chamber:0} °C");
            _temps.Text = temps;

            _ams.Children.Clear();
            foreach (var tray in s.Trays)
            {
                _ams.Children.Add(new Ellipse
                {
                    Width = 14, Height = 14, Margin = new Thickness(0, 0, 6, 0),
                    Fill = TrayBrush(tray.Color),
                    Stroke = tray.Active ? theme.Accent : theme.Muted,
                    StrokeThickness = tray.Active ? 2.5 : 1,
                    ToolTip = $"{tray.Material ?? "Filament"}{(tray.Active ? L.T(" (aktiv)", " (active)") : "")}",
                });
            }
            _ams.Visibility = s.Trays.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
            _status.Text = _connection;
        }

        private static Brush TrayBrush(string color)
        {
            try
            {
                var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(color));
                brush.Freeze();
                return brush;
            }
            catch (FormatException) { return Brushes.Gray; }
        }

        public void Dispose() => _cts.Cancel();
    }
}
