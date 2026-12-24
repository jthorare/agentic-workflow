using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Diagnostics;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Tests.Desktop;

[Lane(TestLane.Unit)]
public sealed class FreezeWatchTests
{
    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero));
    private readonly Queue<Action> _screen = new();
    private readonly List<string> _written = [];
    private bool _shown = true;

    [Fact]
    public void A_blocked_screen_thread_is_written_once_with_its_length()
    {
        using var watch = Watch();

        Pass(watch, 4);   // asked once, answered never: the screen's thread is busy
        Assert.Single(_screen);
        Answer();
        Pass(watch, 1);
        Answer();
        Pass(watch, 1);

        Assert.Equal(["2026-01-02T03:04:07Z\t1500\tHome\tPauseService"], _written);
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
    public void A_computer_that_slept_is_no_freeze()
    {
        using var watch = Watch();

        Pass(watch, 1);
        _clock.Advance(TimeSpan.FromMinutes(5));   // no tick ran either: the whole process stood still
        Answer();
        Pass(watch, 1);

        Assert.Empty(_written);
    }

    [Fact]
    public void A_hidden_window_is_not_asked()
    {
        _shown = false;
        using var watch = Watch();

        Pass(watch, 3);

        Assert.Empty(_screen);
    }

    private FreezeWatch Watch() => new(_screen.Enqueue, () => _shown, static () => ("Home", "PauseService"), _written.Add, _clock);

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
}
