namespace Dusk.Core;

/// <summary>
/// "Every weekday at 23:30". The countdown starts <see cref="Lead"/> before, so
/// the usual tray countdown, +10 and cancel are all there; an occurrence that
/// passed while the PC was off or asleep is simply skipped.
/// </summary>
public sealed record Schedule
{
    public static readonly TimeSpan Lead = TimeSpan.FromMinutes(10);
    public const int AllDays = 0b111_1111;

    public bool Enabled { get; init; }
    public PowerAction Action { get; init; } = PowerAction.Shutdown;
    /// <summary>Minutes after midnight, local time.</summary>
    public int MinuteOfDay { get; init; } = 23 * 60 + 30;
    /// <summary>Bit per <see cref="DayOfWeek"/> (bit 0 = Sunday).</summary>
    public int Days { get; init; } = AllDays;

    public bool On(DayOfWeek d) => (Days & (1 << (int)d)) != 0;

    /// <summary>The first occurrence strictly after <paramref name="nowLocal"/>, or null if no day is chosen.</summary>
    public DateTime? Next(DateTime nowLocal)
    {
        if (!Enabled || (Days & AllDays) == 0) return null;
        for (int i = 0; i <= 7; i++)
        {
            var day = nowLocal.Date.AddDays(i);
            var at = day.AddMinutes(MinuteOfDay);
            if (at > nowLocal && On(day.DayOfWeek)) return at;
        }
        return null;
    }

    /// <summary>The occurrence whose countdown should be running now, if any.</summary>
    public DateTime? Due(DateTime nowLocal) =>
        Next(nowLocal) is { } next && next - nowLocal <= Lead ? next : null;

    public Schedule Normalized() => this with
    {
        MinuteOfDay = Math.Clamp(MinuteOfDay, 0, 24 * 60 - 1),
        Days = Days & AllDays,
        Action = Enum.IsDefined(Action) ? Action : PowerAction.Shutdown,
    };
}
