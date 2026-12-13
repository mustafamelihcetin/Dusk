using System.Windows.Threading;
using Dusk.Core;
using Dusk.Services;

namespace Dusk;

/// <summary>
/// Owns the single running countdown (and, for conditions, the watch that
/// starts it) and turns their steps into events for the windows and the tray.
/// Lives on the UI thread.
/// </summary>
public sealed class TimerController
{
    private readonly DispatcherTimer _timer, _probeTimer;
    private readonly Probes _probes = new();
    private Countdown? _countdown;
    private Watch? _watch;
    private bool _force;
    private Schedule _schedule = new();
    private DateTime? _lastScheduled;

    public TimerController()
    {
        // Fast enough for a smooth ring; all decisions use the wall clock anyway.
        _timer = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(200) };
        _timer.Tick += (_, _) => OnTick();
        // Conditions and the schedule are checked once a second.
        _probeTimer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(1) };
        _probeTimer.Tick += (_, _) => OnProbe();
        _probeTimer.Start();
    }

    /// <summary>The countdown, once one runs (for a watch: once its condition is met).</summary>
    public Countdown? Current => _countdown;
    /// <summary>The condition being waited for, if any.</summary>
    public Watch? Watching => _watch;
    /// <summary>The last reading, for the screen while watching.</summary>
    public Probe LastProbe { get; private set; }
    public bool IsRunning => _countdown is not null || _watch is not null;

    /// <summary>Every tick and every state change.</summary>
    public event EventHandler? Changed;
    /// <summary>Warning period started.</summary>
    public event EventHandler? Warning;
    /// <summary>Countdown ended without running (cancelled, missed, or done).</summary>
    public event EventHandler<string?>? Ended;
    /// <summary>The action could not be performed.</summary>
    public event EventHandler<string>? Failed;
    /// <summary>The schedule started a countdown; the text says when.</summary>
    public event EventHandler<string>? Scheduled;

    public void Start(PowerAction action, int minutes, bool force) =>
        StartSpan(action, TimeSpan.FromMinutes(minutes), force, "dial");

    public void StartSpan(PowerAction action, TimeSpan span, bool force, string source)
    {
        _watch = null;
        _countdown = new Countdown(action, span, DateTime.UtcNow);
        _force = force;
        Log.Write($"Started ({source}): {action}, {span.TotalMinutes:0.#} min, target {_countdown.TargetUtc.ToLocalTime():HH:mm:ss}, force={force}, trial={PowerService.DryRun}");
        KeepAwake.On();
        _timer.Start();
        OnTick();
    }

    /// <summary>Starts waiting for a condition. Returns an error text, or null.</summary>
    public string? StartWatch(Watch watch, bool force)
    {
        if (watch.Kind == TriggerKind.AppExit && !Probes.IsRunning(watch.App!))
            return Loc.AppNotRunning(watch.App!);
        _countdown = null;
        _timer.Stop();
        _watch = watch;
        _force = force;
        Log.Write($"Watching: {watch.Kind} {(watch.App ?? $"{watch.Need.TotalMinutes:0} min")}, then {watch.Action}, force={force}, trial={PowerService.DryRun}");
        // Windows' own sleep timer must not beat the condition.
        KeepAwake.On();
        OnProbe();
        return null;
    }

    public void SetSchedule(Schedule s)
    {
        _schedule = s;
        Autostart.Set(s.Enabled);
        Log.Write(s.Enabled ? $"Schedule: {s.Action} at {s.MinuteOfDay / 60:00}:{s.MinuteOfDay % 60:00}, days mask {s.Days}" : "Schedule off");
    }

    public void Extend(int minutes)
    {
        if (_countdown is null) return;
        _countdown.Extend(TimeSpan.FromMinutes(minutes), DateTime.UtcNow);
        Log.Write($"Extended: +{minutes} min, new target {_countdown.TargetUtc.ToLocalTime():HH:mm:ss}");
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <param name="source">Who cancelled, for the log.</param>
    public void Cancel(string source)
    {
        if (!IsRunning) return;
        Log.Write($"Cancelled ({source})");
        Stop(null);
    }

    /// <summary>Skip the rest of the countdown.</summary>
    public void RunNow()
    {
        if (_countdown is null) return;
        Log.Write("Asked to run now");
        Fire(_countdown.Action);
    }

    private void OnProbe()
    {
        var now = DateTime.UtcNow;
        if (_watch is { } w)
        {
            var p = _probes.Read(w.App, now);
            LastProbe = p;
            if (_countdown is null)
            {
                if (w.Evaluate(p, now))
                {
                    Log.Write($"Condition met ({w.Kind}, held {w.Held:hh\\:mm\\:ss}); warning");
                    _countdown = new Countdown(w.Action, Countdown.WarningLead, now);
                    _timer.Start();
                    OnTick();
                    return;
                }
                Changed?.Invoke(this, EventArgs.Empty);
            }
            else if (!w.Holds(p))
            {
                // Someone came back, or the app reopened: call off the warning, keep watching.
                Log.Write($"Condition broke during the warning ({w.Kind}); watching again");
                _countdown = null;
                _timer.Stop();
                w.Reset();
                Changed?.Invoke(this, EventArgs.Empty);
                Ended?.Invoke(this, Loc.BackToWatching);
            }
            return;
        }

        if (!IsRunning && _schedule.Due(DateTime.Now) is { } due && due != _lastScheduled)
        {
            _lastScheduled = due;
            StartSpan(_schedule.Action, due - DateTime.Now, false, "schedule");
            Scheduled?.Invoke(this, Loc.ScheduledStarted(_schedule.Action, TimeText.At(due, DateTime.Now)));
        }
    }

    private void OnTick()
    {
        if (_countdown is null) return;
        switch (_countdown.Evaluate(DateTime.UtcNow))
        {
            case CountdownStep.Warn:
                Log.Write("Warning shown");
                Changed?.Invoke(this, EventArgs.Empty);
                Warning?.Invoke(this, EventArgs.Empty);
                break;
            case CountdownStep.Fire:
                Fire(_countdown.Action);
                break;
            case CountdownStep.Missed:
                var at = TimeText.TimeOfDay(_countdown.TargetUtc.ToLocalTime());
                Log.Write($"Missed: target {at} had passed (asleep?), not run");
                Stop(Loc.Missed(at));
                break;
            default:
                Changed?.Invoke(this, EventArgs.Empty);
                break;
        }
    }

    private void Fire(PowerAction action)
    {
        var force = _force;
        Stop(null);
        Log.Write($"Time is up: {action} {(PowerService.DryRun ? "(trial, not run)" : "running")}");
        try
        {
            PowerService.Execute(action, force);
            if (PowerService.DryRun)
                Ended?.Invoke(this, Loc.DryRunDone(action));
        }
        catch (Exception e)
        {
            Log.Write("Failed: " + e.Message);
            Failed?.Invoke(this, e.Message);
        }
    }

    private void Stop(string? reason)
    {
        _timer.Stop();
        _countdown = null;
        _watch = null;
        KeepAwake.Off();
        Changed?.Invoke(this, EventArgs.Empty);
        Ended?.Invoke(this, reason);
    }
}
