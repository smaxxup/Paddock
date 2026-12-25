using System.Text.Json.Nodes;
using Paddock.App.Infrastructure;
using Paddock.Core.Control;
using Paddock.Core.Model;
using Paddock.Core.Profiles;
using Paddock.Plugins;

namespace Paddock.App;

/// <summary>Remote control (Stream Deck plugin, "Paddock.exe --toggle", scripts) over a local pipe.</summary>
internal sealed partial class AppController
{
    private ControlServer? _control;

    private void StartControlServer()
    {
        _control = new ControlServer(_dispatcher, HandleControl, () => ControlProtocol.ToJson(BuildControlState()));
        _control.Start();
    }

    /// <summary>Runs on the UI thread with a validated request.</summary>
    private JsonObject HandleControl(JsonObject request)
    {
        var cmd = ControlProtocol.Str(request, "cmd");
        switch (cmd)
        {
            case "toggle":
                ToggleQuickHide();
                break;
            case "show" or "hide":
                _quickHidden = cmd == "hide";
                ApplyVisibility();
                break;
            case "search":
                _search?.Toggle(remote: true);
                break;
            case "profile":
                var name = ControlProtocol.Str(request, "name");
                if (string.IsNullOrWhiteSpace(name)) SelectProfile(null);
                else if (ProfileSelector.Find(_config, name) is { } profile) SelectProfile(profile.Name);
                else return new JsonObject { ["ok"] = false, ["error"] = L.T($"Profil \"{name}\" gibt es nicht.", $"There is no profile \"{name}\".") };
                break;
            case "collapse":
                var target = ControlProtocol.Str(request, "paddock")!;
                if (ControlProtocol.FindPaddock(BuildControlState().Paddocks, target) is not { } paddock || !_windows.TryGetValue(paddock.Id, out var window))
                    return new JsonObject { ["ok"] = false, ["error"] = L.T($"Paddock \"{target}\" gibt es nicht.", $"There is no paddock \"{target}\".") };
                window.ToggleCollapsed();
                break;
        }
        _control?.NotifyChanged();
        return new JsonObject { ["state"] = ControlProtocol.ToJson(BuildControlState()) };
    }

    private ControlState BuildControlState()
    {
        var paddocks = _config.Paddocks
            .Where(f => _windows.ContainsKey(f.Id))
            .Select(f => new PaddockState(f.Id, f.Title, f.Kind.ToString(), f.Collapsed, _windows[f.Id].IsVisible))
            .ToList();
        var values = new List<ValueState>();
        foreach (var (id, w) in _windows)
        {
            if (w.ViewModel.Widget is not IWidgetValues source) continue;
            try
            {
                values.AddRange(source.Values.Select(v => new ValueState($"{id}/{v.Key}", w.ViewModel.Title, v.Label, v.Text,
                    v.Level.ToString().ToLowerInvariant(), v.Progress)));
            }
            catch (Exception ex) { Log.Error($"Plugin {w.ViewModel.Config.PluginId}: Values", ex); }
        }
        return new ControlState(
            UpdateChecker.CurrentVersion.ToString(3),
            _quickHidden,
            _effectiveProfile,
            _config.Profiles.Select(p => p.Name).ToList(),
            paddocks,
            values);
    }
}
