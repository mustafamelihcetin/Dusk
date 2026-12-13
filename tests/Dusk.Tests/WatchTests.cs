using Dusk.Core;

namespace Dusk.Tests;

public class WatchTests
{
    private static readonly DateTime T0 = new(2026, 12, 13, 22, 0, 0, DateTimeKind.Utc);
    private static Probe Calm(TimeSpan idle = default) => new(idle, false, false, 2, 1);

    [Fact]
    public void Idle_fires_once_input_has_stopped_long_enough()
    {
        var w = new Watch(PowerAction.Shutdown, TriggerKind.Idle, TimeSpan.FromMinutes(20));
        Assert.False(w.Evaluate(Calm(TimeSpan.FromMinutes(19)), T0));
        Assert.Equal(0.05, w.FractionLeft, 3);
        Assert.True(w.Evaluate(Calm(TimeSpan.FromMinutes(20)), T0.AddMinutes(1)));
    }

    [Fact]
    public void Idle_does_not_fire_while_a_video_keeps_the_screen_on()
    {
        var w = new Watch(PowerAction.Shutdown, TriggerKind.Idle, TimeSpan.FromMinutes(20));
        var film = Calm(TimeSpan.FromMinutes(90)) with { DisplayHeld = true };
        Assert.False(w.Evaluate(film, T0));
        Assert.False(w.Holds(film));
    }

    [Fact]
    public void App_exit_waits_until_the_app_has_been_gone_for_a_while()
    {
        var w = new Watch(PowerAction.Sleep, TriggerKind.AppExit, TimeSpan.Zero, "obs64");
        var running = Calm() with { AppRunning = true };
        Assert.False(w.Evaluate(running, T0));
        Assert.False(w.Evaluate(Calm(), T0.AddSeconds(1)));          // just closed
        Assert.False(w.Evaluate(running, T0.AddSeconds(5)));         // updater relaunched it
        Assert.False(w.Evaluate(Calm(), T0.AddSeconds(6)));
        Assert.False(w.Evaluate(Calm(), T0.AddSeconds(15)));         // 9 s gone
        Assert.True(w.Evaluate(Calm(), T0.AddSeconds(16)));          // 10 s gone
    }

    [Fact]
    public void Quiet_needs_the_whole_period_and_restarts_on_load()
    {
        var w = new Watch(PowerAction.Shutdown, TriggerKind.Quiet, TimeSpan.FromMinutes(5));
        var busy = Calm() with { NetKBps = 900 };
        Assert.False(w.Evaluate(Calm(), T0));
        Assert.False(w.Evaluate(Calm(), T0.AddMinutes(1)));
        Assert.False(w.Evaluate(busy, T0.AddMinutes(2)));            // download still going
        for (int s = 0; s < 5 * 60; s += 30)
            Assert.False(w.Evaluate(Calm(), T0.AddMinutes(2).AddSeconds(s + 1)));
        Assert.True(w.Evaluate(Calm(), T0.AddMinutes(7).AddSeconds(1)));
    }

    [Fact]
    public void A_gap_in_readings_restarts_the_wait_instead_of_firing_on_wake()
    {
        var w = new Watch(PowerAction.Shutdown, TriggerKind.Quiet, TimeSpan.FromMinutes(5));
        Assert.False(w.Evaluate(Calm(), T0));
        Assert.False(w.Evaluate(Calm(), T0.AddHours(3)));            // woke up from sleep
        for (int m = 1; m < 5; m++)
            Assert.False(w.Evaluate(Calm(), T0.AddHours(3).AddMinutes(m)));
        Assert.True(w.Evaluate(Calm(), T0.AddHours(3).AddMinutes(5)));
    }

    [Fact]
    public void Reset_starts_over()
    {
        var w = new Watch(PowerAction.Shutdown, TriggerKind.Quiet, TimeSpan.FromMinutes(1));
        w.Evaluate(Calm(), T0);
        Assert.True(w.Evaluate(Calm(), T0.AddMinutes(1)));
        w.Reset();
        Assert.False(w.Evaluate(Calm(), T0.AddMinutes(1).AddSeconds(1)));
    }

    [Fact]
    public void Smoother_ignores_a_single_spike_but_follows_lasting_load()
    {
        var s = new Smoother(TimeSpan.FromSeconds(20));
        s.Add(2, TimeSpan.Zero);
        Assert.True(s.Add(100, TimeSpan.FromSeconds(1)) < Watch.QuietCpuPercent);   // one-second spike
        for (int i = 0; i < 60; i++) s.Add(100, TimeSpan.FromSeconds(1));
        Assert.True(s.Value > 90);
    }
}

public class ScheduleTests
{
    // 2026-12-14 is a Monday.
    private static readonly DateTime Mon = new(2026, 12, 14, 20, 0, 0);
    private const int Weekdays = 0b011_1110;

    [Fact]
    public void Next_skips_days_that_are_off()
    {
        var s = new Schedule { Enabled = true, MinuteOfDay = 23 * 60 + 30, Days = Weekdays };
        Assert.Equal(Mon.Date.AddHours(23.5), s.Next(Mon));
        var fridayLate = new DateTime(2026, 12, 18, 23, 45, 0);
        Assert.Equal(new DateTime(2026, 12, 21, 23, 30, 0), s.Next(fridayLate)); // Monday
    }

    [Fact]
    public void Due_only_within_the_lead_and_never_for_a_passed_time()
    {
        var s = new Schedule { Enabled = true, MinuteOfDay = 23 * 60 + 30 };
        Assert.Null(s.Due(Mon.Date.AddHours(23).AddMinutes(19)));
        Assert.Equal(Mon.Date.AddHours(23.5), s.Due(Mon.Date.AddHours(23).AddMinutes(20)));
        Assert.Null(s.Due(Mon.Date.AddHours(23).AddMinutes(40))); // woke after it: skipped
    }

    [Fact]
    public void Off_or_no_days_means_never()
    {
        Assert.Null(new Schedule { Enabled = false }.Next(Mon));
        Assert.Null(new Schedule { Enabled = true, Days = 0 }.Next(Mon));
    }
}

public class CommandTests
{
    [Theory]
    [InlineData("90", 90)]
    [InlineData("45m", 45)]
    [InlineData("2h", 120)]
    [InlineData("1h30m", 90)]
    [InlineData("1h30", 90)]
    public void Durations(string s, int minutes) => Assert.Equal(TimeSpan.FromMinutes(minutes), Command.ParseSpan(s));

    [Theory]
    [InlineData("")]
    [InlineData("0")]
    [InlineData("abc")]
    [InlineData("m30")]
    [InlineData("-5")]
    [InlineData("30x")]
    public void Bad_durations(string s) => Assert.Null(Command.ParseSpan(s));

    [Fact]
    public void Timer_with_action()
    {
        var c = Command.Parse(["--in", "30m", "--action", "sleep"]);
        Assert.Equal((TriggerKind.Timer, PowerAction.Sleep, TimeSpan.FromMinutes(30)), (c.Kind, c.Action, c.Span));
        Assert.True(c.Starts);
        Assert.Null(c.Error);
    }

    [Fact]
    public void At_goes_to_tomorrow_when_the_time_passed()
    {
        var c = Command.Parse(["--at=07:00"]);
        Assert.Equal(TimeSpan.FromHours(9), c.TimerSpan(new DateTime(2026, 12, 13, 22, 0, 0)));
    }

    [Fact]
    public void Watches()
    {
        Assert.Equal((TriggerKind.AppExit, "obs64"), (Command.Parse(["--when-exit", @"C:\OBS\obs64.exe"]) is var a ? (a.Kind, a.App) : default));
        Assert.Equal((TriggerKind.Idle, TimeSpan.FromMinutes(20)), (Command.Parse(["--when-idle", "20"]) is var b ? (b.Kind, b.Span) : default));
        Assert.Equal(TriggerKind.Quiet, Command.Parse(["--when-quiet", "10m"]).Kind);
    }

    [Fact]
    public void Plain_launch_starts_nothing_and_lang_value_is_skipped()
    {
        var c = Command.Parse(["--lang", "en", "--tray"]);
        Assert.False(c.Starts);
        Assert.True(c.Tray);
        Assert.Null(c.Error);
    }

    [Theory]
    [InlineData("--in", "soon")]
    [InlineData("--at", "25:00")]
    [InlineData("--action", "explode")]
    [InlineData("--in", "13h")]
    public void Errors_are_reported(string flag, string value) => Assert.NotNull(Command.Parse([flag, value]).Error);
}
