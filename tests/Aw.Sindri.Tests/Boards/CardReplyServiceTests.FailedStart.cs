using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Views;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.Boards;

/// <summary>A start that failed: the card's seat says why, and a press still works.</summary>
public sealed partial class CardReplyServiceTests
{
    [Theory]
    [InlineData("", "Press Start to try again.")]
    [InlineData(Typed, "Your message is kept. Press Start to try again.")]
    public async Task A_failed_start_is_said_on_a_seat_that_still_takes_a_wake(string text, string fix)
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var first = await Never.Start(w);
        _ = await first.Waker().Handle(Wake(First, text: text), Token);
        first.Views.Launches.Add(TimedOut(Assert.Single(await Requests(w))));

        var seat = (await first.Seat()).Value;

        Assert.Equal(("none", "wake"), (seat.State, seat.Route));
        Assert.Null(seat.Refusal);   // why: an app from before this field reads a refusal as "no press"
        Assert.Equal((SindriErrors.LaunchTimedOut.Code, "tmux did not answer in time.", fix), (seat.LastFailure?.Code, seat.LastFailure?.Detail, seat.LastFailure?.Fix));
    }

    [Theory]
    [InlineData("SND-LAUNCH-009", "tmux could not start the session: no space for new pane", "tmux could not start the session.", "Press Start to try again.")]
    [InlineData("SND-LAUNCH-009", "the launcher did not answer within its limit", "The agent didn't start in time.", "Press Start to try again.")]
    [InlineData("SND-LAUNCH-003", "codex is not in the catalog", "The agent's program was not found: codex is not in the catalog.", "Install it, then press Start.")]
    [InlineData("SND-LAUNCH-004", "the Step's worktree could not be created at /tmp/x", "The agent's checkout could not be made.", "Check the repository on this computer, then press Start.")]
    [InlineData("SND-LAUNCH-001", "the viewer failed", "The agent's terminal window didn't open.", "Press Start to try again.")]
    [InlineData("SND-LAUNCH-011", "launcher.json isn't valid", "Sindri's launcher.json isn't valid.", "Correct the file, then press Start.")]
    [InlineData("SND-LAUNCH-007", "the launch was interrupted", "Sindri stopped while the agent was starting.", "Press Start to try again.")]
    [InlineData("SND-LAUNCH-010", "codex reached its budget", "The agent's budget for today is used up.", "Start it tomorrow, or raise the budget.")]
    [InlineData("SND-LAUNCH-003", "", "The agent's program was not found: claude.", "Install it, then press Start.")]
    [InlineData("SND-LAUNCH-016", "judge not found", "The sandbox's self-check failed: judge not found.", "Repair what it names (sindri doctor lists it), then press Start.")]
    [InlineData("SND-TEST-001", "the helper is gone.\nsecond line", "The agent didn't start (SND-TEST-001): the helper is gone.", "Repair that, then press Start.")]
    [InlineData("SND-TEST-001", "GH_TOKEN=abc123 was refused", "The agent didn't start (SND-TEST-001): GH_TOKEN=... was refused.", "Repair that, then press Start.")]
    [InlineData("SND-TEST-001", "", "The agent didn't start (SND-TEST-001).", "Press Start to try again.")]
    [InlineData("SND-LAUNCH-025", "T3 Code didn't answer (fix: open T3 Code)", "T3 Code can't be reached: T3 Code didn't answer.", "Start T3 Code, then press Start.")]
    [InlineData("SND-TEST-001", "no helper (looked in (a); fix: add it).", "The agent didn't start (SND-TEST-001): no helper.", "Repair that, then press Start.")]
    [InlineData("SND-LAUNCH-013", "agy can't take the model", "The agent can't run with the chosen model or permissions: agy can't take the model.", "Choose another model or agent, then press Start.")]
    public async Task Each_cause_of_a_failed_start_has_its_own_sentence(string code, string message, string detail, string fix)
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var (first, asked) = await OneStart(w);
        first.Views.Launches.Add(Failed(asked) with { Code = code, Message = message });

        var seat = (await first.Seat()).Value;

        Assert.Equal((code, detail, fix), (seat.LastFailure?.Code, seat.LastFailure?.Detail, seat.LastFailure?.Fix));
    }

    [Theory]
    [InlineData("tmux is not installed", TmuxProblem.NotInstalled)]   // why: this row and the next two are what an older Sindri recorded
    [InlineData("The session host is not usable here: tmux not-installed", TmuxProblem.NotInstalled)]
    [InlineData("The session host is not usable here: tmux too-old (3.0; 3.2 or newer is needed)", TmuxProblem.TooOld)]
    [InlineData(null, TmuxProblem.NotInstalled)]
    [InlineData(null, TmuxProblem.TooOld)]
    [InlineData(null, TmuxProblem.NoAnswer)]
    [InlineData(null, TmuxProblem.Broken)]
    public async Task A_tmux_that_cannot_run_an_agent_is_said_in_the_shared_words(string? recorded, string problem)
    {
        var words = TmuxProblem.Of(problem, OperatingSystem.IsMacOS());
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var (first, asked) = await OneStart(w);
        first.Views.Launches.Add(Failed(asked) with { Code = SindriErrors.LaunchTimedOut.Code, Message = recorded ?? words.Text });

        var seat = (await first.Seat()).Value;

        Assert.Equal((words.What, words.Fix is null ? "Press Start to try again." : words.Fix + ", then press Start."), (seat.LastFailure?.Detail, seat.LastFailure?.Fix));
    }

    [Theory]
    [InlineData(false)]   // why: the newer start failed, and a late event on the older row doesn't hide that
    [InlineData(true)]    // why: the newer start worked, and a late event on the older row doesn't bring its failure back
    public async Task The_last_start_is_the_one_asked_for_last(bool newerWorked)
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var (first, asked) = await OneStart(w);
        first.Views.Launches.Add(TimedOut(asked));
        _ = await first.Waker().Handle(Wake(Second, text: string.Empty), Token);
        var again = (await Requests(w))[1];
        var older = newerWorked ? TimedOut(asked) : Running(asked) with { Ended = new LaunchEnd(SessionEndReason.Exit, ExitCode: 0, KnownInstants.Epoch.AddHours(1)) };
        var newer = newerWorked ? Running(again) with { Ended = new LaunchEnd(SessionEndReason.Exit, ExitCode: 0, KnownInstants.Epoch.AddHours(1)) } : TimedOut(again);
        first.Views.Launches[^1] = older with { Sequence = 9 };
        first.Views.Launches.Add(newer with { RequestedAt = older.RequestedAt.AddMinutes(1), Sequence = 6 });

        var seat = (await first.Seat()).Value;

        Assert.Equal(newerWorked, seat.LastFailure is null);
    }

    [Fact]
    public async Task A_workflows_later_launch_on_the_card_clears_the_reason()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var (first, asked) = await OneStart(w);
        var failed = TimedOut(asked);
        first.Views.Launches.Add(failed);
        first.Views.Runs.Add(FinishedRun());
        first.Views.Launches.Add(Running(asked) with { Id = _other, RequestedAt = failed.RequestedAt.AddMinutes(1), Step = new LaunchStep { Run = "nightly@3:1" } });

        var seat = (await first.Seat()).Value;

        Assert.Null(seat.LastFailure);
    }

    [Fact]
    public async Task A_workflow_steps_failed_launch_is_not_the_cards_failed_start()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var (first, asked) = await OneStart(w);
        var own = TimedOut(asked);
        first.Views.Launches.Add(own);
        first.Views.Runs.Add(FinishedRun());
        first.Views.Launches.Add(own with { Id = _other, RequestedAt = own.RequestedAt.AddMinutes(1), Step = new LaunchStep { Run = "nightly@3:1" } });

        var seat = (await first.Seat()).Value;

        Assert.Null(seat.LastFailure);
    }

    [Theory]
    [InlineData(1, 3, true)]
    [InlineData(0, 3, false)]     // why: a person who quits the agent leaves it with 0
    [InlineData(1, 600, false)]   // why: an agent that worked for a while did not end at once
    public async Task An_agent_that_ended_at_once_is_said(int exit, int afterSeconds, bool said)
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var (first, asked) = await OneStart(w);
        var began = Running(asked);
        first.Views.Launches.Add(began with { OutcomeAt = KnownInstants.Epoch, Ended = new LaunchEnd(SessionEndReason.Exit, exit, KnownInstants.Epoch.AddSeconds(afterSeconds)) });

        var seat = (await first.Seat()).Value;

        Assert.Equal(said ? "The agent ended at once." : null, seat.LastFailure?.Detail);
    }

    [Fact]
    public async Task The_reason_goes_with_the_next_start_that_works()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var (first, asked) = await OneStart(w);
        first.Views.Launches.Add(TimedOut(asked));
        _ = await first.Waker().Handle(Wake(Second, text: string.Empty), Token);
        var again = (await Requests(w))[1];
        first.Views.Launches.Add(Running(again) with { RequestedAt = TimedOut(asked).RequestedAt.AddMinutes(1), Sequence = 9 });

        var seat = (await first.Seat()).Value;

        Assert.Null(seat.LastFailure);
    }

    [Fact]
    public async Task A_second_press_near_the_end_of_a_long_start_starts_no_second_agent()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var waker = (await Never.Start(w)).Waker();
        var one = await waker.Handle(Wake(First, text: string.Empty), Token);
        w.Slice.Clock.Advance(LaunchRules.Deadline - TimeSpan.FromSeconds(1));

        var two = await waker.Handle(Wake(Second, text: string.Empty), Token);

        _ = Assert.Single(await Requests(w));
        Assert.Equal(one.Value.Launch, two.Value.Launch);
    }

    private static readonly LaunchId _other = LaunchId.From("LCH-99999999999999999999999999999999");

    private static WorkflowRunRow FinishedRun() => new(
        WorkflowRunId.From("nightly@3:1"), WorkflowId.From("WF-00000000000000000000000000000001"), 3, """{"kind":"manual","payload":{"cardId":"crd-1"}}""", "succeeded",
        Error: null, KnownInstants.Epoch, EndedAt: KnownInstants.Epoch, LastNodeId: null, ItemId: A.FirstItemId, Sequence: 1);

    private static async Task<(Never First, ItemOpenRequested Asked)> OneStart(World w)
    {
        var first = await Never.Start(w);
        _ = await first.Waker().Handle(Wake(First, text: string.Empty), Token);
        return (first, Assert.Single(await Requests(w)));
    }

    private static LaunchRow TimedOut(ItemOpenRequested asked) =>
        Failed(asked) with { Code = SindriErrors.LaunchTimedOut.Code, Message = "tmux did not start the session within 15 s", Sequence = 5 };
}
