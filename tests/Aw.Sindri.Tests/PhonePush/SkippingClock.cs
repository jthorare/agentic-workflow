using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.PhonePush;

/// <summary>A clock where every wait is over at once: the time moves on by what was waited for. The time of day can be set wrong by <see cref="Skew"/>.</summary>
internal sealed class SkippingClock : FakeTimeProvider
{
    public SkippingClock()
        : base(new DateTimeOffset(2026, 12, 28, 12, 0, 0, TimeSpan.Zero))
    {
    }

    private readonly TaskCompletionSource _waiting = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public List<TimeSpan> Waits { get; } = [];

    public TimeSpan Skew { get; set; }

    public Action? OnWait { get; set; }

    /// <summary>Gets or sets a value indicating whether a wait never ends by itself.</summary>
    public bool Held { get; set; }

    public Task Waiting => _waiting.Task;

    public override DateTimeOffset GetUtcNow() => base.GetUtcNow() + Skew;

    // FakeTimeProvider derives timestamps from GetUtcNow. Only the wall clock should jump.
    public override long GetTimestamp() => base.GetUtcNow().Ticks;

    public override long TimestampFrequency => TimeSpan.TicksPerSecond;

    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
    {
        var timer = base.CreateTimer(callback, state, dueTime, period);
        Waits.Add(dueTime);
        OnWait?.Invoke();
        _ = _waiting.TrySetResult();
        if (!Held)
        {
            Advance(dueTime);
        }

        return timer;
    }
}
