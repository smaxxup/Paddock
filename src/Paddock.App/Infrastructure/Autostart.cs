using System.Security.Principal;
using Microsoft.Win32;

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
    private const int TriggerLogon = 9, ActionExec = 0, CreateOrUpdate = 6, LogonInteractiveToken = 3, RunLevelLeastPrivilege = 0;
    private const int NormalPriority = 4; // the default, 7, means "below normal" for CPU and disk

    private static string ExePath => Environment.ProcessPath!;
    private static string LegacyCommand => $"\"{ExePath}\""; // up to 0.4.0
    private static string RunCommand => $"\"{ExePath}\" {Argument}";
    private static string UserSid => WindowsIdentity.GetCurrent().User!.Value;
    // All users share the scheduler's root folder, so the name has to be unique per user.
    private static string TaskName => $"{ValueName} Autostart-{UserSid}";

    public static bool IsEnabled => IsTaskEnabled() || RunValue() is { } value && (Same(value, RunCommand) || Same(value, LegacyCommand));

    public static void Set(bool enabled)
    {
        var task = enabled && CreateTask();
        if (!enabled) DeleteTask();

        // Never both at once: Paddock would be started a second time for nothing.
        using var key = Registry.CurrentUser.CreateSubKey(RunKey);
        if (enabled && !task) key.SetValue(ValueName, RunCommand);
        else key.DeleteValue(ValueName, throwOnMissingValue: false);
    }

    /// <summary>Replaces the Run entry written by older versions, unless the user switched it off in Task Manager.</summary>
    public static void MigrateRunEntry()
    {
        try
        {
            if (RunValue() is not { } value || !Same(value, LegacyCommand) || SwitchedOffInTaskManager()) return;
            Set(true);
            Log.Info(L.T("Autostart umgestellt: ", "Autostart changed: ") + (IsTaskEnabled() ? L.T("Paddock startet jetzt direkt bei der Anmeldung.", "Paddock now starts right at logon.") : L.T("Aufgabenplanung nicht nutzbar, Run-Eintrag bleibt.", "Task Scheduler cannot be used, keeping the Run entry.")));
        }
        catch (Exception ex) { Log.Warn(L.T($"Autostart nicht umgestellt: {ex.Message}", $"Autostart not changed: {ex.Message}")); }
    }

    private static bool Same(string a, string b) => a.Equals(b, StringComparison.OrdinalIgnoreCase);

    private static string? RunValue()
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunKey);
        return key?.GetValue(ValueName) as string;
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

    private static bool IsTaskEnabled()
    {
        try
        {
            var task = Connect().GetFolder(@"\").GetTask(TaskName);
            return (bool)task.Enabled && Same((string)task.Definition.Actions[1].Path, ExePath);
        }
        catch (FileNotFoundException) { return false; }
        catch (Exception ex)
        {
            Log.Warn(L.T($"Autostart-Aufgabe nicht lesbar: {ex.Message}", $"Cannot read the autostart task: {ex.Message}"));
            return false;
        }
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
