using Microsoft.Extensions.Time.Testing;

namespace Aw.RemoteLink.Tests.Support;

/// <summary>
/// The fake clock as a background loop sees it, knowing which waits are armed and not over. A test steps only while the loop waits on the clock,
/// so no step is lost to a loop that hasn't reached its delay yet and nothing depends on real-time sleeps.
/// </summary>
internal sealed class SteppedClock(FakeTimeProvider fake) : TimeProvider
{
    private int _armed;

    public override TimeZoneInfo LocalTimeZone => fake.LocalTimeZone;

    public override long TimestampFrequency => fake.TimestampFrequency;

    public override DateTimeOffset GetUtcNow() => fake.GetUtcNow();

    public override long GetTimestamp() => fake.GetTimestamp();

    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period) =>
        dueTime == Timeout.InfiniteTimeSpan ? fake.CreateTimer(callback, state, dueTime, period) : new Wait(this, callback, state, dueTime);

    /// <summary>Waits until the loop waits on the clock, then advances it by <paramref name="by"/>.</summary>
    public async Task Step(TimeSpan by)
    {
        await Armed();
        fake.Advance(by);
    }

    /// <summary>Advances the clock when nothing should be waiting on it.</summary>
    public void Advance(TimeSpan by) => fake.Advance(by);

    /// <summary>Waits until the loop waits on the clock, or <paramref name="orElse"/> holds.</summary>
    public async Task Armed(Func<bool>? orElse = null)
    {
        for (var waited = 0; Volatile.Read(ref _armed) == 0 && orElse?.Invoke() != true; waited += 2)
        {
            Assert.True(waited < 5000, "the loop didn't arm its next wait within 5 s");
            await Task.Delay(2, TestContext.Current.CancellationToken);
        }
    }

    // One wait: it counts as armed from its creation until it fires or is disposed, whichever comes first.
    private sealed class Wait : ITimer
    {
        private readonly SteppedClock _clock;
        private readonly ITimer _timer;
        private int _over;

        internal Wait(SteppedClock clock, TimerCallback callback, object? state, TimeSpan dueTime)
        {
            _clock = clock;
            _ = Interlocked.Increment(ref clock._armed);
            _timer = clock.Make(
                s =>
                {
                    End();
                    callback(s);
                },
                state,
                dueTime);
        }

        public bool Change(TimeSpan dueTime, TimeSpan period) => _timer.Change(dueTime, period);

        public void Dispose()
        {
            End();
            _timer.Dispose();
        }

        public ValueTask DisposeAsync()
        {
            End();
            return _timer.DisposeAsync();
        }

        private void End()
        {
            if (Interlocked.Exchange(ref _over, 1) == 0)
            {
                _ = Interlocked.Decrement(ref _clock._armed);
            }
        }
    }

    private ITimer Make(TimerCallback callback, object? state, TimeSpan dueTime) => fake.CreateTimer(callback, state, dueTime, Timeout.InfiniteTimeSpan);
}
