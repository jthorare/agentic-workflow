using Microsoft.Extensions.Time.Testing;
using Xunit;

namespace Aw.RemoteLink.Testing;

/// <summary>
/// The fake clock as a background loop sees it, knowing which waits are armed and not over. A test steps only while the loop waits on the clock,
/// so no step is lost to a loop that hasn't reached its delay yet and nothing depends on real-time sleeps.
/// </summary>
/// <param name="fake">The clock it steps.</param>
public sealed class SteppedClock(FakeTimeProvider fake) : TimeProvider
{
    private int _armed;

    /// <summary>Gets how many waits are armed and not over, for a test that has to know that two loops both wait before it steps.</summary>
    public int Waits => Volatile.Read(ref _armed);

    /// <inheritdoc />
    public override TimeZoneInfo LocalTimeZone => fake.LocalTimeZone;

    /// <inheritdoc />
    public override long TimestampFrequency => fake.TimestampFrequency;

    /// <inheritdoc />
    public override DateTimeOffset GetUtcNow() => fake.GetUtcNow();

    /// <inheritdoc />
    public override long GetTimestamp() => fake.GetTimestamp();

    /// <inheritdoc />
    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period) =>
        dueTime == Timeout.InfiniteTimeSpan ? fake.CreateTimer(callback, state, dueTime, period) : new Wait(this, callback, state, dueTime);

    /// <summary>Waits until the loop waits on the clock, then advances it by <paramref name="by"/>.</summary>
    /// <param name="by">How far.</param>
    /// <param name="orElse">As for <see cref="Armed"/>: when it holds and nothing is waiting, the clock isn't advanced.</param>
    /// <returns>A task that completes after the step.</returns>
    public async Task Step(TimeSpan by, Func<bool>? orElse = null)
    {
        await Armed(orElse).ConfigureAwait(false);
        if (orElse is not null && Volatile.Read(ref _armed) == 0)
        {
            return;   // the loop finished instead of waiting again
        }

        fake.Advance(by);
    }

    /// <summary>Advances the clock when nothing should be waiting on it.</summary>
    /// <param name="by">How far.</param>
    public void Advance(TimeSpan by) => fake.Advance(by);

    /// <summary>Waits until the loop waits on the clock, or <paramref name="orElse"/> holds.</summary>
    /// <param name="orElse">Ends the wait early when it holds, or null.</param>
    /// <returns>A task that completes when it does.</returns>
    public async Task Armed(Func<bool>? orElse = null)
    {
        for (var waited = 0; Volatile.Read(ref _armed) == 0 && orElse?.Invoke() != true; waited += 2)
        {
            if (waited >= 5000)
            {
                throw new InvalidOperationException("the loop didn't arm its next wait within 5 s");
            }

            await Task.Delay(2, TestContext.Current.CancellationToken).ConfigureAwait(false);
        }
    }

    // One wait: it counts as armed once its timer exists and until it fires or is disposed. Counting it earlier would let a test step past a timer that
    // another thread is still making, as often as that thread is paused.
    private sealed class Wait : ITimer
    {
        private readonly SteppedClock _clock;
        private readonly ITimer _timer;
        private readonly Lock _lock = new();
        private bool _counted;
        private bool _over;

        internal Wait(SteppedClock clock, TimerCallback callback, object? state, TimeSpan dueTime)
        {
            _clock = clock;
            _timer = clock.Make(
                s =>
                {
                    End();
                    callback(s);
                },
                state,
                dueTime);
            lock (_lock)
            {
                if (!_over)
                {
                    _counted = true;
                    _ = Interlocked.Increment(ref clock._armed);
                }
            }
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
            lock (_lock)
            {
                _over = true;
                if (_counted)
                {
                    _counted = false;
                    _ = Interlocked.Decrement(ref _clock._armed);
                }
            }
        }
    }

    private ITimer Make(TimerCallback callback, object? state, TimeSpan dueTime) => fake.CreateTimer(callback, state, dueTime, Timeout.InfiniteTimeSpan);
}
