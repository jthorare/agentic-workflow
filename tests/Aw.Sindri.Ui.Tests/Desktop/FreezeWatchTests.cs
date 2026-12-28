using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Diagnostics;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Tests.Desktop;

[Lane(TestLane.Unit)]
public sealed class FreezeWatchTests
{
    private readonly HandTicked _clock = new();
    private readonly Queue<Action> _screen = new();
    private readonly List<string> _written = [];

    [Fact]
    public void A_blocked_screen_thread_is_written_once_with_the_time_without_an_answer()
    {
        using var watch = Watch();
        Pass(watch, 1);
        Answer();

        Pass(watch, 4);   // asked once, answered never: the screen's thread is busy
        _ = Assert.Single(_screen);
        Answer();
        Pass(watch, 1);
        Answer();
        Pass(watch, 1);

        Assert.Equal(["2026-01-02T03:04:12Z\tno answer for 2000 ms\tHome\tPauseService"], _written);
    }

    [Fact]
    public void A_screen_thread_that_answers_in_time_is_not_written()
    {
        using var watch = Watch();

        for (var i = 0; i < 5; i++)
        {
            Pass(watch, 1);
            Answer();
        }

        Assert.Empty(_written);
    }

    [Fact]
    public void A_computer_that_slept_with_a_question_out_is_no_freeze()
    {
        using var watch = Watch();

        Pass(watch, 1);
        _clock.Advance(TimeSpan.FromMinutes(5));   // no tick ran either: the whole process stood still
        Answer();
        Pass(watch, 1);

        Assert.Empty(_written);
    }

    [Fact]
    public void A_sleep_is_not_part_of_the_next_freeze()
    {
        using var watch = Watch();
        Pass(watch, 1);
        Answer();

        _clock.Advance(TimeSpan.FromMinutes(5));
        Pass(watch, 4);
        Answer();
        Pass(watch, 1);

        Assert.Equal(["2026-01-02T03:09:12Z\tno answer for 2000 ms\tHome\tPauseService"], _written);
    }

    [Fact]
    public void Nothing_is_asked_while_the_app_is_starting()
    {
        using var watch = new FreezeWatch(_screen.Enqueue, static () => ("Home", null), _written.Add, _clock);
        watch.Show();

        Pass(watch, 9);
        Assert.Empty(_screen);
        Pass(watch, 2);

        _ = Assert.Single(_screen);
    }

    [Fact]
    public void A_hidden_window_has_no_timer_and_an_older_question_is_dropped()
    {
        using var watch = Watch();
        Pass(watch, 1);

        watch.Hide();
        Assert.Equal(0, _clock.Running);
        _clock.Advance(TimeSpan.FromSeconds(1));
        Answer();   // the question from before the window was hidden
        watch.Show();
        Assert.Equal(1, _clock.Running);
        Pass(watch, 1);

        Assert.Empty(_written);
        _ = Assert.Single(_screen);
    }

    // Past the app's start, with the window shown.
    private FreezeWatch Watch()
    {
        var watch = new FreezeWatch(_screen.Enqueue, static () => ("Home", "PauseService"), _written.Add, _clock);
        _clock.Advance(FreezeWatch.Start);
        watch.Show();
        return watch;
    }

    // One tick each half second, as the timer makes them.
    private void Pass(FreezeWatch watch, int ticks)
    {
        for (var i = 0; i < ticks; i++)
        {
            watch.Tick();
            _clock.Advance(FreezeWatch.Every);
        }
    }

    private void Answer()
    {
        while (_screen.TryDequeue(out var step))
        {
            step();
        }
    }

    /// <summary>A fake clock whose timers never fire: the test ticks by hand, and counts the timers that are there.</summary>
    private sealed class HandTicked() : FakeTimeProvider(new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero))
    {
        public int Running { get; private set; }

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            Running++;
            return new Unfired(this);
        }

        private sealed class Unfired(HandTicked clock) : ITimer
        {
            private bool _disposed;

            public bool Change(TimeSpan dueTime, TimeSpan period) => !_disposed;

            public void Dispose() => End();

            public ValueTask DisposeAsync()
            {
                End();
                return ValueTask.CompletedTask;
            }

            private void End()
            {
                if (!_disposed)
                {
                    _disposed = true;
                    clock.Running--;
                }
            }
        }
    }
}
