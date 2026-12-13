namespace Dusk.Core;

/// <summary>What starts the countdown.</summary>
public enum TriggerKind
{
    /// <summary>A fixed duration or time of day (the dial).</summary>
    Timer,
    /// <summary>Nobody has touched the keyboard or mouse for N minutes.</summary>
    Idle,
    /// <summary>A chosen app has closed (every one of its processes).</summary>
    AppExit,
    /// <summary>Processor and network have been quiet for N minutes (download, render, update done).</summary>
    Quiet,
}

/// <summary>One reading of the machine, taken about once a second.</summary>
/// <param name="IdleFor">Time since the last keyboard or mouse input.</param>
/// <param name="DisplayHeld">Some app asks Windows to keep the screen on (video, presentation).</param>
/// <param name="AppRunning">At least one process of the watched app exists.</param>
/// <param name="CpuPercent">Smoothed processor load, 0–100.</param>
/// <param name="NetKBps">Smoothed network traffic, both directions, in KB/s.</param>
public readonly record struct Probe(TimeSpan IdleFor, bool DisplayHeld, bool AppRunning, double CpuPercent, double NetKBps);

/// <summary>
/// Waits for a condition to hold, then asks for the usual one-minute warning.
/// Pure logic, driven by the wall clock like <see cref="Countdown"/>.
///
/// Differences from the usual "fire when the threshold is crossed":
/// - Idle ignores the time while something holds the screen on (a film is not idleness).
/// - App exit waits until no process of the app has existed for a few seconds,
///   so multi-process apps and self-restarting updaters don't fire it early.
/// - Quiet needs smoothed load to stay under the line for the whole period, not one sample.
/// - A gap in readings (the PC slept) restarts the wait instead of firing on wake.
/// </summary>
public sealed class Watch
{
    public const double QuietCpuPercent = 10;
    public const double QuietNetKBps = 50;
    public static readonly TimeSpan AppGoneFor = TimeSpan.FromSeconds(10);

    private DateTime? _since;   // start of the current unbroken stretch (Quiet, AppExit)
    private DateTime? _last;

    public Watch(PowerAction action, TriggerKind kind, TimeSpan need, string? app = null)
    {
        if (kind == TriggerKind.Timer) throw new ArgumentException("Timer is not a watch.", nameof(kind));
        if (kind == TriggerKind.AppExit && string.IsNullOrWhiteSpace(app)) throw new ArgumentException("App name needed.", nameof(app));
        if (kind != TriggerKind.AppExit && need <= TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(need));
        Action = action;
        Kind = kind;
        App = app;
        Need = kind == TriggerKind.AppExit ? AppGoneFor : need;
    }

    public PowerAction Action { get; }
    public TriggerKind Kind { get; }
    public string? App { get; }
    /// <summary>How long the condition must hold.</summary>
    public TimeSpan Need { get; }
    /// <summary>How long it has held so far (as of the last reading).</summary>
    public TimeSpan Held { get; private set; }

    /// <summary>Fraction still to wait: 1 at the start, 0 when the condition is met.</summary>
    public double FractionLeft => Need <= TimeSpan.Zero ? 0 : Math.Clamp(1 - Held / Need, 0, 1);

    /// <summary>Whether the condition is true right now, ignoring how long.</summary>
    public bool Holds(Probe p) => Kind switch
    {
        TriggerKind.Idle => !p.DisplayHeld,
        TriggerKind.AppExit => !p.AppRunning,
        TriggerKind.Quiet => p.CpuPercent < QuietCpuPercent && p.NetKBps < QuietNetKBps,
        _ => false,
    };

    /// <summary>Feeds one reading. True when the condition has held long enough.</summary>
    public bool Evaluate(Probe p, DateTime nowUtc)
    {
        if (_last is { } last && nowUtc - last > Countdown.MissedGrace)
            _since = null; // asleep or frozen: what happened meanwhile is unknown
        _last = nowUtc;

        if (!Holds(p)) { _since = null; Held = TimeSpan.Zero; return false; }

        if (Kind == TriggerKind.Idle)
        {
            Held = p.IdleFor; // Windows already measures the unbroken stretch
        }
        else
        {
            _since ??= nowUtc;
            Held = nowUtc - _since.Value;
        }
        return Held >= Need;
    }

    /// <summary>Starts the wait over (after the warning was cancelled by activity).</summary>
    public void Reset()
    {
        _since = null;
        Held = TimeSpan.Zero;
    }
}

/// <summary>
/// Exponential moving average with a time constant, so readings taken at
/// uneven intervals smooth the same way. One spike doesn't break "quiet".
/// </summary>
public sealed class Smoother(TimeSpan tau)
{
    private double? _value;

    public double Value => _value ?? 0;

    public double Add(double sample, TimeSpan dt)
    {
        if (_value is not { } v || dt <= TimeSpan.Zero) return (_value = sample).Value;
        var a = 1 - Math.Exp(-dt.TotalSeconds / tau.TotalSeconds);
        return (_value = v + a * (sample - v)).Value;
    }
}
