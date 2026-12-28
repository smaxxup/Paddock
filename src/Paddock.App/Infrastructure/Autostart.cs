using System.Diagnostics;
using System.Security.Principal;
using Microsoft.Win32;
using Paddock.Core.Startup;

namespace Paddock.App.Infrastructure;

/// <summary>
/// Per-user autostart as a logon task of the Windows Task Scheduler. No admin rights, no services, no shell extensions.
/// </summary>
/// <remarks>
/// Explorer works through HKCU\...\Run one entry after the other and only once the desktop has settled; with many
/// autostart programs that took almost two minutes. Logon tasks start together with Explorer. The Run entry remains
/// as fallback where tasks are not allowed (group policy).
/// </remarks>
internal static class Autostart
{
    /// <summary>Tells Paddock that Explorer may still be starting, see <see cref="StartupOptions.WaitForDesktop"/>.</summary>
    public const string Argument = "--autostart";

    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ApprovedKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";
    private const string ValueName = "Paddock";

    // Task Scheduler constants (taskschd.h)
    private const int TriggerLogon = 9, ActionExec = 0, Update = 4, CreateOrUpdate = 6, LogonInteractiveToken = 3, RunLevelLeastPrivilege = 0;
    private const int NormalPriority = 4; // the default, 7, means "below normal" for CPU and disk

    private static string ExePath => Environment.ProcessPath!;
    private static string LegacyCommand => $"\"{ExePath}\""; // up to 0.4.0
    private static string RunCommand => $"\"{ExePath}\" {Argument}";
    private static string UserSid => WindowsIdentity.GetCurrent().User!.Value;
    // All users share the scheduler's root folder, so the name has to be unique per user.
    private static string TaskName => $"{ValueName} Autostart-{UserSid}";

    /// <summary>
    /// Also true for an entry that starts another Paddock (see <see cref="AutostartDecision"/>): hiding it would leave
    /// nothing to switch it off with. Only an entry whose file is gone counts as off.
    /// </summary>
    public static bool IsEnabled => StartsPaddock(TaskEntry()) || StartsPaddock(RunEntry());

    private static bool StartsPaddock(AutostartEntry? entry) =>
        entry is { Enabled: true, FileMissing: false } && AutostartDecision.IsPaddock(entry.Path);

    public static void Set(bool enabled)
    {
        var task = enabled && CreateTask();
        if (!enabled) DeleteTask();

        // Never both at once: Paddock would be started a second time for nothing.
        using var key = Registry.CurrentUser.CreateSubKey(RunKey);
        if (enabled && !task) key.SetValue(ValueName, RunCommand);
        else key.DeleteValue(ValueName, throwOnMissingValue: false);
    }

    /// <summary>
    /// Lets entries that start an older or deleted Paddock start this one, and replaces the Run entry of old versions by a task.
    /// Entries the user switched off stay as they are.
    /// </summary>
    /// <param name="ownDataFolder">--config or portable: such a copy never takes over from the installed one.</param>
    public static void UpdateEntries(bool ownDataFolder)
    {
        if (ownDataFolder || IsDevelopmentBuild) return;
        try
        {
            var version = FileVersion(ExePath);
            var task = TaskEntry();
            if (task is not null && Decide(task, version) == AutostartAction.TakeOver)
            {
                RedirectTask();
                LogTakeOver(task, version);
            }

            if (RunEntry() is not { Enabled: true } run) return;
            var takeOver = Decide(run, version) == AutostartAction.TakeOver;
            if (!takeOver && !Same(RunValue()!, LegacyCommand)) return;
            if (takeOver) LogTakeOver(run, version);
            if (task is { Enabled: false }) { SetRunValue(); return; } // the user switched the task off: do not bring it back
            Set(true);
            Log.Info(L.T("Autostart umgestellt: ", "Autostart changed: ") + (RunValue() is null ? L.T("Paddock startet jetzt direkt bei der Anmeldung.", "Paddock now starts right at logon.") : L.T("Aufgabenplanung nicht nutzbar, Run-Eintrag bleibt.", "Task Scheduler cannot be used, keeping the Run entry.")));
        }
        catch (Exception ex) { Log.Warn(L.T($"Autostart nicht umgestellt: {ex.Message}", $"Autostart not changed: {ex.Message}")); }
    }

    private static AutostartAction Decide(AutostartEntry entry, Version? version)
    {
        var action = AutostartDecision.Decide(entry, ExePath, version, mayChange: true);
        if (action == AutostartAction.KeepOther)
            Log.Info(L.T($"Autostart startet ein anderes Paddock ({entry.Version?.ToString() ?? "Version unbekannt"}) und bleibt so: {entry.Path}",
                $"Autostart starts another Paddock ({entry.Version?.ToString() ?? "unknown version"}) and is left as it is: {entry.Path}"));
        return action;
    }

    private static void LogTakeOver(AutostartEntry old, Version? version)
    {
        var was = old.FileMissing ? L.T("Datei fehlt", "file is missing") : old.Version?.ToString();
        Log.Info(L.T($"Autostart zeigte auf {old.Path} ({was}) und startet jetzt {ExePath} ({version}).",
            $"Autostart pointed to {old.Path} ({was}) and now starts {ExePath} ({version})."));
    }

    /// <summary>Releases are a single file; a build from the source tree has its Paddock.dll next to it.</summary>
    private static bool IsDevelopmentBuild => File.Exists(Path.ChangeExtension(ExePath, ".dll"));

    private static AutostartEntry Entry(string? path, bool enabled)
    {
        var file = AutostartDecision.Clean(path);
        var exists = File.Exists(file);
        // On a drive that is not connected right now (USB, network) the file is not gone.
        var missing = !exists && Path.GetPathRoot(file) is { Length: > 0 } root && Directory.Exists(root);
        return new AutostartEntry(file, enabled, missing, exists ? FileVersion(file) : null);
    }

    private static Version? FileVersion(string path)
    {
        try
        {
            var info = FileVersionInfo.GetVersionInfo(path);
            return info.FileVersion is null ? null : new Version(info.FileMajorPart, info.FileMinorPart, info.FileBuildPart, info.FilePrivatePart);
        }
        catch (IOException) { return null; }
    }

    private static bool Same(string a, string b) => a.Equals(b, StringComparison.OrdinalIgnoreCase);

    private static string? RunValue()
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunKey);
        return key?.GetValue(ValueName) as string;
    }

    private static AutostartEntry? RunEntry() =>
        RunValue() is { } value ? Entry(AutostartDecision.PathFromCommand(value), !SwitchedOffInTaskManager()) : null;

    private static void SetRunValue()
    {
        using var key = Registry.CurrentUser.CreateSubKey(RunKey);
        key.SetValue(ValueName, RunCommand);
    }

    private static bool SwitchedOffInTaskManager()
    {
        using var key = Registry.CurrentUser.OpenSubKey(ApprovedKey);
        return key?.GetValue(ValueName) is byte[] { Length: > 0 } state && (state[0] & 1) != 0;
    }

    // --- task scheduler (COM, late bound) ------------------------------------------------------------------

    private static dynamic Connect()
    {
        dynamic service = Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service", throwOnError: true)!)!;
        service.Connect();
        return service;
    }

    private static AutostartEntry? TaskEntry()
    {
        try
        {
            var task = Connect().GetFolder(@"\").GetTask(TaskName);
            return Entry((string)task.Definition.Actions[1].Path, (bool)task.Enabled);
        }
        catch (FileNotFoundException) { return null; }
        catch (Exception ex)
        {
            Log.Warn(L.T($"Autostart-Aufgabe nicht lesbar: {ex.Message}", $"Cannot read the autostart task: {ex.Message}"));
            return null;
        }
    }

    /// <summary>Changes only what is started; everything the user may have set in the Task Scheduler stays.</summary>
    private static void RedirectTask()
    {
        var folder = Connect().GetFolder(@"\");
        var definition = folder.GetTask(TaskName).Definition;
        var action = definition.Actions[1];
        action.Path = ExePath;
        action.WorkingDirectory = Path.GetDirectoryName(ExePath);
        folder.RegisterTaskDefinition(TaskName, definition, Update, null, null, LogonInteractiveToken);
    }

    private static bool CreateTask()
    {
        try
        {
            var service = Connect();
            var definition = service.NewTask(0);
            definition.RegistrationInfo.Description = L.T("Startet Paddock bei der Anmeldung. Ein-/Ausschalten: Paddock → Einstellungen → Mit Windows starten.",
                "Starts Paddock at logon. Switch on/off: Paddock → Settings → Start with Windows.");
            definition.Principal.UserId = UserSid;
            definition.Principal.LogonType = LogonInteractiveToken;
            definition.Principal.RunLevel = RunLevelLeastPrivilege;

            var settings = definition.Settings;
            settings.Priority = NormalPriority;
            settings.ExecutionTimeLimit = "PT0S"; // the default would end Paddock after three days
            settings.DisallowStartIfOnBatteries = false;
            settings.StopIfGoingOnBatteries = false;

            var trigger = definition.Triggers.Create(TriggerLogon);
            trigger.UserId = UserSid;

            var action = definition.Actions.Create(ActionExec);
            action.Path = ExePath;
            action.Arguments = Argument;
            action.WorkingDirectory = Path.GetDirectoryName(ExePath);

            service.GetFolder(@"\").RegisterTaskDefinition(TaskName, definition, CreateOrUpdate, null, null, LogonInteractiveToken);
            return true;
        }
        catch (Exception ex)
        {
            Log.Warn(L.T($"Autostart-Aufgabe nicht angelegt, nutze den Run-Eintrag: {ex.Message}",
                $"Autostart task not created, using the Run entry: {ex.Message}"));
            return false;
        }
    }

    private static void DeleteTask()
    {
        try { Connect().GetFolder(@"\").DeleteTask(TaskName, 0); }
        catch (FileNotFoundException) { /* there was none */ }
        catch (Exception ex) { Log.Warn(L.T($"Autostart-Aufgabe nicht entfernt: {ex.Message}", $"Autostart task not removed: {ex.Message}")); }
    }
}
