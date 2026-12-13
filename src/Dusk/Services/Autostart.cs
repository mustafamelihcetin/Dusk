using System.IO;
using Microsoft.Win32;

namespace Dusk.Services;

/// <summary>
/// Starts Dusk quietly in the notification area at sign-in, only while a
/// repeating schedule is on. Per-user, no admin rights.
/// </summary>
public static class Autostart
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string Name = "Dusk";

    public static void Set(bool on)
    {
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
}
