using Avalonia.Controls;
using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Contracts.Boards;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Phone.Mate;
using Aw.Sindri.Ui.Phone.Terminal;
using Aw.Sindri.Ui.Phone.ViewModels;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Phone.Tests.Mate;

/// <summary>The phone's Mate tab: the Mate's terminal while it runs, and a restart only after "are you sure".</summary>
[Lane(TestLane.Unit)]
public sealed class PhoneMateTests
{
    private static readonly Error _lost = new("SND-CLI-001", ErrorKind.Unavailable, "not running");

    private readonly FakeTimeProvider _clock = new(KnownInstants.Epoch);
    private readonly List<FakeTerminal> _opened = [];
    private Result<MateStatusView> _status = Status("running");
    private Result<MateStatusView> _restarted = Status("running");
    private int _restarts;
    private int _starts;

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private static MateStatusView Status(string state) => new(state, "snd-mate");

    private PhoneMateViewModel Mate() => new(
        _ => Task.FromResult(_status),
        _ =>
        {
            _restarts++;
            return Task.FromResult(_restarted);
        },
        _ =>
        {
            _starts++;
            return Task.FromResult(_restarted);
        },
        target =>
        {
            var terminal = new FakeTerminal(target);
            _opened.Add(terminal);
            return terminal;
        },
        _clock);

    private IEnumerable<WallTarget> Streaming => _opened.Where(static t => !t.Closed).Select(static t => t.Target);

    [Fact]
    public async Task A_running_mate_streams_only_while_the_tab_shows()
    {
        using var mate = Mate();

        await mate.Refresh(Cancel);
        Assert.Empty(_opened);
        mate.Shown(on: true);
        await mate.Refresh(Cancel);

        Assert.Equal([new WallTarget("claude-code", "snd-mate")], Streaming);
        mate.Shown(on: false);
        Assert.Empty(Streaming);
        mate.Shown(on: true);
        _ = Assert.Single(Streaming);
    }

    [Theory]
    [InlineData("stopped", "Start the Mate")]
    [InlineData("stale", "Restart")]
    public async Task A_mate_that_does_not_run_has_no_terminal_and_says_what_to_do(string state, string action)
    {
        _status = Status(state);
        using var mate = Mate();
        mate.Shown(on: true);

        await mate.Refresh(Cancel);

        Assert.Empty(_opened);
        Assert.Equal(action, mate.ActionLabel);
        Assert.NotEmpty(mate.Message);
    }

    // why: since issue 5966 Sindri starts such a Mate again without a tap
    [Fact]
    public async Task A_mate_from_before_a_restart_says_that_it_comes_back_by_itself()
    {
        _status = Status("stale");
        using var mate = Mate();
        mate.Shown(on: true);

        await mate.Refresh(Cancel);

        Assert.Contains("brings it back by itself", mate.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("running", "Restart the Mate?")]
    [InlineData("stale", "Restart the Mate?")]
    [InlineData("stopped", "Start the Mate?")]
    public async Task A_start_or_restart_waits_for_are_you_sure(string state, string question)
    {
        _status = Status(state);
        using var mate = Mate();
        mate.Shown(on: true);
        await mate.Refresh(Cancel);

        await mate.Act.Run();
        Assert.True(mate.IsAsking);
        Assert.Equal(question, mate.Question);
        Assert.Equal(0, _restarts);
        await mate.Keep.Run();
        Assert.False(mate.IsAsking);
        await mate.Act.Run();
        await mate.Confirm.Run();

        // a stopped Mate is started with the call that never replaces one; only Restart may stop a Mate
        Assert.Equal((state == "stopped" ? 1 : 0, state == "stopped" ? 0 : 1), (_starts, _restarts));
        Assert.False(mate.IsAsking);
        _ = Assert.Single(Streaming);
    }

    // why: a yes from before the link dropped must not restart anything later
    [Fact]
    public async Task Leaving_the_tab_withdraws_the_question()
    {
        using var mate = Mate();
        mate.Shown(on: true);
        await mate.Refresh(Cancel);
        await mate.Act.Run();

        mate.Shown(on: false);
        await mate.Confirm.Run();

        Assert.False(mate.IsAsking);
        Assert.Equal(0, _restarts);
    }

    [Fact]
    public async Task A_question_is_withdrawn_when_the_mate_changes_under_it()
    {
        _status = Status("stopped");
        using var mate = Mate();
        mate.Shown(on: true);
        await mate.Refresh(Cancel);
        await mate.Act.Run();

        _status = Status("running");
        await mate.Refresh(Cancel);
        await mate.Confirm.Run();

        Assert.False(mate.IsAsking);
        Assert.Equal((0, 0), (_starts, _restarts));
    }

    // a lost answer says nothing about what the computer did
    [Fact]
    public async Task A_lost_answer_does_not_claim_the_restart_failed()
    {
        _restarted = SindriUiErrors.Unreachable.With("the link dropped");
        using var mate = Mate();
        mate.Shown(on: true);
        await mate.Refresh(Cancel);
        await mate.Act.Run();
        await mate.Confirm.Run();

        Assert.StartsWith("No answer from your computer.", mate.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_start_the_computer_cannot_judge_says_why_and_offers_to_try_again()
    {
        const string Reason = "Sindri can't tell right now whether the Mate is running.";
        _status = Status("stopped");
        _restarted = new Error("SND-MATE-008", ErrorKind.Unavailable, Reason);
        using var mate = Mate();
        mate.Shown(on: true);
        await mate.Refresh(Cancel);
        await mate.Act.Run();
        await mate.Confirm.Run();

        Assert.Equal((Reason, "Try again", true), (mate.Message, mate.ActionLabel, mate.ShowsAction));
        await mate.Act.Run();
        await mate.Confirm.Run();
        Assert.Equal((2, 0), (_starts, _restarts));
    }

    [Fact]
    public async Task A_mate_that_turns_out_stale_drops_cannot_tell_and_offers_restart()
    {
        _status = Status("stopped");
        _restarted = new Error("SND-MATE-008", ErrorKind.Unavailable, "Sindri can't tell right now whether the Mate is running.");
        using var mate = Mate();
        mate.Shown(on: true);
        await mate.Refresh(Cancel);
        await mate.Act.Run();
        await mate.Confirm.Run();

        _status = Status("stale");
        await mate.Refresh(Cancel);

        Assert.Equal("Restart", mate.ActionLabel);
        Assert.StartsWith("The Mate is left from before", mate.Message, StringComparison.Ordinal);
    }

    // why: a button drawn from a state that couldn't be read would act on a guess
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_failed_read_offers_no_start_only_to_try_again(bool readBefore)
    {
        _status = Status("stopped");
        using var mate = Mate();
        mate.Shown(on: true);
        if (readBefore)
        {
            await mate.Refresh(Cancel);
        }

        _status = SindriUiErrors.Unreachable.With("the link dropped");
        await mate.Refresh(Cancel);
        Assert.Equal(("Try again", true), (mate.ActionLabel, mate.ShowsAction));

        _status = Status("stopped");
        var look = mate.Act.Run();
        _clock.Advance(TimeSpan.FromSeconds(1));
        await look;

        Assert.False(mate.IsAsking);
        Assert.Equal("Start the Mate", mate.ActionLabel);
    }

    // the computer stops the old Mate first, so a failed restart reads "stopped": that must not hide why it failed
    [Theory]
    [InlineData("running")]
    [InlineData("stopped")]
    public async Task A_failed_start_or_restart_stays_said_while_the_mate_reads_stopped(string before)
    {
        _status = Status(before);
        _restarted = _lost;
        using var mate = Mate();
        mate.Shown(on: true);
        await mate.Refresh(Cancel);
        await mate.Act.Run();
        _status = Status("stopped");
        await mate.Confirm.Run();

        await mate.Refresh(Cancel);
        Assert.Contains("not running", mate.Message, StringComparison.Ordinal);
        _status = Status("running");
        await mate.Refresh(Cancel);
        Assert.Empty(mate.Message);
    }

    [Fact]
    public async Task A_failed_restart_is_said_and_not_sent_again()
    {
        _restarted = _lost;
        using var mate = Mate();
        mate.Shown(on: true);
        await mate.Refresh(Cancel);
        await mate.Act.Run();
        await mate.Confirm.Run();

        await mate.Refresh(Cancel);
        mate.Shown(on: false);
        mate.Shown(on: true);
        await mate.Reload.Run();
        await mate.Confirm.Run();

        Assert.Equal(1, _restarts);
        Assert.Contains("not running", mate.Message, StringComparison.Ordinal);
        _ = Assert.Single(Streaming);
    }

    [Fact]
    public async Task A_failed_read_says_why_and_keeps_the_terminal()
    {
        using var mate = Mate();
        mate.Shown(on: true);
        await mate.Refresh(Cancel);

        _status = _lost;
        await mate.Refresh(Cancel);

        _ = Assert.Single(Streaming);
        Assert.Contains("not running", mate.Message, StringComparison.Ordinal);
    }

    private sealed class FakeTerminal(WallTarget target) : IWallTerminal
    {
        public WallTarget Target { get; } = target;

        public bool Closed { get; private set; }

        public Control View => null!;

        public void Dispose() => Closed = true;
    }
}
