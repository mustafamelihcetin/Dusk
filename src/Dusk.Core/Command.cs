using System.Globalization;

namespace Dusk.Core;

/// <summary>
/// A request from the command line. Sent to the running Dusk if there is one.
///   --in 30m | 1h30m | 90         start a countdown (plain number = minutes)
///   --at 23:45                    start a countdown to that time of day
///   --when-idle 20                when nobody has used the PC for 20 minutes
///   --when-exit name              when the app (process name, e.g. "obs64") closes
///   --when-quiet 10               when CPU and network have been quiet for 10 minutes
///   --action shutdown|restart|sleep|signout   (default: shutdown)
///   --force                       close apps with unsaved work
///   --cancel                      cancel whatever is running
///   --tray                        start in the notification area, no window
/// </summary>
public sealed record Command
{
    public PowerAction Action { get; init; } = PowerAction.Shutdown;
    public TriggerKind Kind { get; init; } = TriggerKind.Timer;
    /// <summary>Timer: the countdown. Idle/Quiet: how long the condition must hold.</summary>
    public TimeSpan Span { get; init; }
    /// <summary>Timer only: a time of day instead of a duration.</summary>
    public TimeOnly? At { get; init; }
    public string? App { get; init; }
    public bool Force { get; init; }
    public bool Cancel { get; init; }
    public bool Tray { get; init; }

    /// <summary>True when the command asks for something to start.</summary>
    public bool Starts => Kind != TriggerKind.Timer || Span > TimeSpan.Zero || At is not null;

    /// <summary>Error text (English, for the console and the log) or null.</summary>
    public string? Error { get; init; }

    /// <summary>The countdown length for a Timer command at <paramref name="nowLocal"/>.</summary>
    public TimeSpan TimerSpan(DateTime nowLocal)
    {
        if (At is not { } at) return Span;
        var target = nowLocal.Date + at.ToTimeSpan();
        if (target <= nowLocal) target = target.AddDays(1);
        return target - nowLocal;
    }

    public static Command Parse(IReadOnlyList<string> args)
    {
        var c = new Command();
        for (int i = 0; i < args.Count; i++)
        {
            var (name, inline) = Split(args[i]);
            string? Value() => inline ?? (i + 1 < args.Count ? args[++i] : null);

            switch (name)
            {
                case "--in":
                    c = ParseSpan(Value()) is { } s ? c with { Kind = TriggerKind.Timer, Span = s } : Fail(c, "--in needs a duration like 30m or 1h30m");
                    break;
                case "--at":
                    c = TimeOnly.TryParseExact(Value() ?? "", ["H:mm", "HH:mm"], CultureInfo.InvariantCulture, DateTimeStyles.None, out var t)
                        ? c with { Kind = TriggerKind.Timer, At = t } : Fail(c, "--at needs a time like 23:45");
                    break;
                case "--when-idle":
                    c = ParseSpan(Value()) is { } idle ? c with { Kind = TriggerKind.Idle, Span = idle } : Fail(c, "--when-idle needs minutes");
                    break;
                case "--when-quiet":
                    c = ParseSpan(Value()) is { } quiet ? c with { Kind = TriggerKind.Quiet, Span = quiet } : Fail(c, "--when-quiet needs minutes");
                    break;
                case "--when-exit":
                    c = CleanApp(Value()) is { } app ? c with { Kind = TriggerKind.AppExit, App = app } : Fail(c, "--when-exit needs an app name");
                    break;
                case "--action":
                    c = ParseAction(Value()) is { } a ? c with { Action = a } : Fail(c, "--action is shutdown, restart, sleep or signout");
                    break;
                case "--force": c = c with { Force = true }; break;
                case "--cancel": c = c with { Cancel = true }; break;
                case "--tray": c = c with { Tray = true }; break;
                case "--lang": if (inline is null) i++; break; // handled by StartupOptions
            }
        }
        if (c.Span > TimeSpan.FromMinutes(Settings.MaxMinutes))
            c = Fail(c, $"at most {Settings.MaxMinutes / 60} hours");
        return c;
    }

    private static Command Fail(Command c, string why) => c with { Error = c.Error ?? why };

    private static (string name, string? inline) Split(string a)
    {
        a = a.Trim();
        int eq = a.IndexOf('=');
        return eq > 0 && a.StartsWith("--") ? (a[..eq].ToLowerInvariant(), a[(eq + 1)..]) : (a.ToLowerInvariant(), null);
    }

    /// <summary>"90" (minutes), "45m", "2h", "1h30m", "1h30". Null if not positive.</summary>
    public static TimeSpan? ParseSpan(string? s)
    {
        s = s?.Trim().ToLowerInvariant();
        if (string.IsNullOrEmpty(s)) return null;
        if (int.TryParse(s, NumberStyles.None, CultureInfo.InvariantCulture, out var plain))
            return plain > 0 ? TimeSpan.FromMinutes(plain) : null;

        int total = 0, num = 0;
        bool digits = false, any = false;
        foreach (var ch in s)
        {
            if (char.IsAsciiDigit(ch)) { num = checked(num * 10 + (ch - '0')); digits = true; if (num > 100_000) return null; continue; }
            if (!digits) return null;
            switch (ch)
            {
                case 'h': total += num * 60; break;
                case 'm': total += num; break;
                default: return null;
            }
            num = 0; digits = false; any = true;
        }
        if (digits) { if (!any) return null; total += num; } // "1h30": trailing minutes
        return total > 0 ? TimeSpan.FromMinutes(total) : null;
    }

    private static PowerAction? ParseAction(string? s) => s?.Trim().ToLowerInvariant() switch
    {
        "shutdown" or "kapat" => PowerAction.Shutdown,
        "restart" or "reboot" or "yenidenbaslat" => PowerAction.Restart,
        "sleep" or "uyku" => PowerAction.Sleep,
        "signout" or "logoff" or "cikis" => PowerAction.SignOut,
        _ => null,
    };

    /// <summary>"C:\x\obs64.exe" or "obs64.exe" → "obs64".</summary>
    public static string? CleanApp(string? s)
    {
        s = s?.Trim().Trim('"');
        if (string.IsNullOrEmpty(s)) return null;
        s = Path.GetFileName(s);
        if (s.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) s = s[..^4];
        return s.Length == 0 ? null : s;
    }
}
