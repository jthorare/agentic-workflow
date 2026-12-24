using Avalonia.Controls;
using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Api.Boards;
using Aw.Sindri.Ui.Phone.Mate;
using Aw.Sindri.Ui.Phone.Terminal;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Phone.Tests.Mate;

/// <summary>A start that has had no answer for a while (issue 6138): nothing is sent a second time, and no timer outlives its start.</summary>
[Lane(TestLane.Unit)]
public sealed class PhoneMateSlowStartTests
{
    private readonly CountingClock _clock = new();
    private readonly TaskCompletionSource<Result<MateStatusView>> _answer = new();
    private string _state = "running";
    private int _sent;

    [Fact]
    public void While_the_first_restart_is_open_no_second_one_is_offered_and_its_answer_clears_the_sentence() => UiPump.Run(async () =>
    {
        using var mate = await Asked();
        var first = mate.Confirm.Run();
        _clock.Advance(TimeSpan.FromSeconds(30));
        await Task.Yield();

        await mate.Act.Run();
        Assert.Equal(("Try again", "The first start is still open on your computer."), (mate.ActionLabel, mate.Message));
        await mate.Act.Run();
        Assert.Equal((false, 1), (mate.IsAsking, _sent));

        _answer.SetResult(new MateStatusView("running", "snd-mate"));
        await first;

        Assert.Equal(("Restart", string.Empty), (mate.ActionLabel, mate.Message));
    });

    [Fact]
    public void A_Mate_that_the_first_start_made_is_not_offered_a_restart_before_its_answer() => UiPump.Run(async () =>
    {
        _state = "stopped";
        using var mate = await Asked();
        var first = mate.Confirm.Run();
        _clock.Advance(TimeSpan.FromSeconds(30));
        await Task.Yield();
        await mate.Act.Run();

        _state = "running";
        await mate.Refresh(TestContext.Current.CancellationToken);
        Assert.Equal((false, string.Empty), (mate.ShowsAction, mate.Message));

        _answer.SetResult(new MateStatusView("running", "snd-mate"));
        await first;
        Assert.Equal((true, "Restart"), (mate.ShowsAction, mate.ActionLabel));
    });

    [Theory]
    [InlineData("answered")]
    [InlineData("disposed")]
    [InlineData("given up")]
    public void No_timer_outlives_its_start(string end) => UiPump.Run(async () =>
    {
        using var mate = await Asked();
        var first = mate.Confirm.Run();
        Assert.Equal(1, _clock.Timers);

        if (string.Equals(end, "disposed", StringComparison.Ordinal))
        {
            mate.Dispose();
        }
        else if (string.Equals(end, "given up", StringComparison.Ordinal))
        {
            _clock.Advance(TimeSpan.FromSeconds(30));
            await Task.Yield();
            await mate.Act.Run();
        }
        else
        {
            _answer.SetResult(new MateStatusView("running", "snd-mate"));
            await first;
        }

        Assert.Equal(0, _clock.Timers);
    });

    // A tab on screen with "are you sure" up.
    private async Task<PhoneMateViewModel> Asked()
    {
        var mate = new PhoneMateViewModel(
            _ => Task.FromResult<Result<MateStatusView>>(new MateStatusView(_state, "snd-mate")),
            _ => Send(),
            _ => Send(),
            static target => new NoTerminal(),
            _clock);
        await mate.Refresh(TestContext.Current.CancellationToken);
        mate.Shown(on: true);
        await mate.Act.Run();
        return mate;
    }

    private Task<Result<MateStatusView>> Send()
    {
        _sent++;
        return _answer.Task;
    }

    // Counts the timers that are still set.
    private sealed class CountingClock() : FakeTimeProvider(KnownInstants.Epoch)
    {
        internal int Timers { get; private set; }

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            Timers++;
            return new Counted(base.CreateTimer(callback, state, dueTime, period), this);
        }

        private sealed class Counted(ITimer timer, CountingClock clock) : ITimer
        {
            private bool _gone;

            public bool Change(TimeSpan dueTime, TimeSpan period) => timer.Change(dueTime, period);

            public void Dispose()
            {
                Gone();
                timer.Dispose();
            }

            public ValueTask DisposeAsync()
            {
                Gone();
                return timer.DisposeAsync();
            }

            private void Gone()
            {
                if (!_gone)
                {
                    _gone = true;
                    clock.Timers--;
                }
            }
        }
    }

    private sealed class NoTerminal : IWallTerminal
    {
        public Control View => null!;   // why: nothing is drawn here

        public void Dispose()
        {
        }
    }
}
