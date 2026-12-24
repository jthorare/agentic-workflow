namespace Aw.Sindri.Ui.iOS.Host.Fixtures;

/// <summary>A clock whose timers never fire, so a sample chat reads once and its picture is the same each time.</summary>
/// <param name="step">How far each look at the clock moves it.</param>
internal sealed class StillClock(TimeSpan step = default) : TimeProvider
{
    private DateTimeOffset _now = new(2026, 1, 1, 9, 30, 0, TimeSpan.Zero);

    public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;

    public override DateTimeOffset GetUtcNow() => _now += step;

    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period) => new Never();

    private sealed class Never : ITimer
    {
        public bool Change(TimeSpan dueTime, TimeSpan period) => true;

        public void Dispose()
        {
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
