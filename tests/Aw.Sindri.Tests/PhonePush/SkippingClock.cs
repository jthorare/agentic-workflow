using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.PhonePush;

/// <summary>A clock where every wait is over at once: the time moves on by what was waited for.</summary>
internal sealed class SkippingClock : FakeTimeProvider
{
    public SkippingClock()
        : base(new DateTimeOffset(2026, 12, 28, 12, 0, 0, TimeSpan.Zero))
    {
    }

    public List<TimeSpan> Waits { get; } = [];

    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
    {
        var timer = base.CreateTimer(callback, state, dueTime, period);
        Waits.Add(dueTime);
        Advance(dueTime);
        return timer;
    }
}
