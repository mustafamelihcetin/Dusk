using System.IO;
using Microsoft.Win32;

namespace Dusk.Services;

/// <summary>
/// Starts Dusk quietly in the notification area at sign-in, only while a
/// repeating schedule is on. Per-user, no admin rights.
/// The setup copy uses the user's Run key. The Microsoft Store copy can't (its registry
/// writes stay inside the package), so it uses the package's own startup task instead.
/// </summary>
public static class Autostart
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string Name = "Dusk";
    /// <summary>Same id as the StartupTask in store\AppxManifest.xml.</summary>
    private const string TaskId = "DuskStartup";

    /// <summary>Running as the Store package (it has a package identity).</summary>
    public static bool IsPackaged { get; } = HasIdentity();

    private static bool HasIdentity()
    {
        try { return Windows.ApplicationModel.Package.Current is not null; }
        catch (InvalidOperationException) { return false; } // not packaged
    }

    /// <summary>The Store copy started by Windows at sign-in: stay in the tray, like "--tray" for the setup copy.</summary>
    public static bool StartedAtSignIn
    {
        get
        {
            if (!IsPackaged) return false;
            try { return Windows.ApplicationModel.AppInstance.GetActivatedEventArgs()?.Kind == Windows.ApplicationModel.Activation.ActivationKind.StartupTask; }
            catch (Exception e) { Log.Write("Activation kind unknown: " + e.Message); return false; }
        }
    }

    public static void Set(bool on)
    {
        if (IsPackaged) { _ = SetTask(on); return; }
        try
        {
            using var key = Registry.CurrentUser.CreateSubKey(RunKey);
            if (on && Environment.ProcessPath is { } exe)
                key.SetValue(Name, $"\"{exe}\" --tray");
            else if (key.GetValue(Name) is not null)
                key.DeleteValue(Name, false);
        }
        catch (Exception e) when (e is UnauthorizedAccessException or System.Security.SecurityException or IOException)
        {
            Log.Write("Autostart not changed: " + e.Message);
        }
    }

    private static async Task SetTask(bool on)
    {
        try
        {
            var task = await Windows.ApplicationModel.StartupTask.GetAsync(TaskId);
            if (!on) { if (task.State == Windows.ApplicationModel.StartupTaskState.Enabled) task.Disable(); return; }
            if (task.State is Windows.ApplicationModel.StartupTaskState.Enabled or Windows.ApplicationModel.StartupTaskState.EnabledByPolicy) return;
            // If the user turned Dusk off in Settings › Apps › Startup, Windows keeps it off: that is their call.
            var state = await task.RequestEnableAsync();
            Log.Write("Startup task: " + state);
        }
        catch (Exception e) { Log.Write("Startup task not changed: " + e.Message); }
    }
}