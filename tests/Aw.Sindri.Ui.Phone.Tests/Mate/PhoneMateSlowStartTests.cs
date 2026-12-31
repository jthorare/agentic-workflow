using Avalonia.Controls;
using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Contracts.Boards;
using Aw.Sindri.Ui.Api;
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
    private Task? _first;

    [Fact]
    public void While_the_first_restart_is_open_no_second_one_is_offered_and_its_answer_clears_the_sentence() => UiPump.Run(async () =>
    {
        using var mate = await Asked();
        var first = mate.Confirm.Run();
        _clock.Advance(TimeSpan.FromSeconds(30));
        await Task.Yield();

        await Look(mate);
        Assert.Equal(("Check again", "Your computer hasn't answered yet. It may still be restarting the Mate."), (mate.ActionLabel, mate.Message));
        await Look(mate);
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
        await Look(mate);

        _state = "running";
        await mate.Refresh(TestContext.Current.CancellationToken);
        Assert.Equal((false, string.Empty), (mate.ShowsAction, mate.Message));

        _answer.SetResult(new MateStatusView("running", "snd-mate"));
        await first;
        Assert.Equal((true, "Restart"), (mate.ShowsAction, mate.ActionLabel));
    });

    [Fact]
    public void A_start_that_is_given_up_says_that_it_may_still_be_starting() => UiPump.Run(async () =>
    {
        _state = "stopped";
        using var mate = await GivenUp();

        Assert.Equal((true, "Check again", "Your computer hasn't answered yet. It may still be starting the Mate."), (mate.ShowsAction, mate.ActionLabel, mate.Message));
    });

    [Fact]
    public void A_given_up_start_that_gets_no_answer_says_nothing_about_a_Mate_that_runs() => UiPump.Run(async () =>
    {
        _state = "stopped";
        using var mate = await GivenUp();
        _state = "running";
        await mate.Refresh(TestContext.Current.CancellationToken);

        _answer.SetResult(SindriUiErrors.Unreachable.With("the link dropped"));
        await _first!;

        Assert.Equal((string.Empty, "Restart"), (mate.Message, mate.ActionLabel));
    });

    [Fact]
    public void A_given_up_restart_that_gets_no_answer_says_so() => UiPump.Run(async () =>
    {
        using var mate = await GivenUp();

        _answer.SetResult(SindriUiErrors.Unreachable.With("the link dropped"));
        await _first!;

        Assert.Equal("No answer from your computer. This is what runs now.", mate.Message);
    });

    [Theory]
    [InlineData("unread")]
    [InlineData("stopped")]
    public void A_read_that_no_longer_finds_it_running_brings_the_button_back(string next) => UiPump.Run(async () =>
    {
        _state = "stopped";
        using var mate = await GivenUp();
        _state = "running";
        await mate.Refresh(TestContext.Current.CancellationToken);
        Assert.False(mate.ShowsAction);

        _state = next;
        await mate.Refresh(TestContext.Current.CancellationToken);

        Assert.Equal((true, "Check again"), (mate.ShowsAction, mate.ActionLabel));
        if (string.Equals(next, "stopped", StringComparison.Ordinal))
        {
            Assert.Equal("Your computer hasn't answered yet. It may still be starting the Mate.", mate.Message);
        }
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
            await Look(mate);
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
            _ => Task.FromResult(Read()),
            _ => Send(),
            _ => Send(),
            static target => new NoTerminal(),
            _clock);
        await mate.Refresh(TestContext.Current.CancellationToken);
        mate.Shown(on: true);
        await mate.Act.Run();
        return mate;
    }

    // A tab whose start was sent and then given up on.
    private async Task<PhoneMateViewModel> GivenUp()
    {
        var mate = await Asked();
        _first = mate.Confirm.Run();
        _clock.Advance(TimeSpan.FromSeconds(30));
        await Task.Yield();
        await Look(mate);
        return mate;
    }

    // A tap that only reads: it ends after the time it is shown for.
    private async Task Look(PhoneMateViewModel mate)
    {
        var look = mate.Act.Run();
        _clock.Advance(TimeSpan.FromSeconds(1));
        await look;
    }

    private Task<Result<MateStatusView>> Send()
    {
        _sent++;
        return _answer.Task;
    }

    private Result<MateStatusView> Read()
    {
        if (string.Equals(_state, "unread", StringComparison.Ordinal))
        {
            return SindriUiErrors.Unreachable.With("the link dropped");
        }

        return new MateStatusView(_state, "snd-mate");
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
