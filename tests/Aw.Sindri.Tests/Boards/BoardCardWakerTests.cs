using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Forge;
using Aw.Sindri.Core.Graph.Blocks;

namespace Aw.Sindri.Tests.Boards;

/// <summary>One agent per red pull request, and once per commit (issue 5979): what the runs and agents of a card mean for a red event.</summary>
[Lane(TestLane.Unit)]
public sealed class BoardCardWakerTests
{
    [Fact]
    public async Task The_agent_of_the_cards_run_gets_one_line_that_names_the_pull_request_and_the_commit()
    {
        using var rig = await BoardWakeRig.Start();
        var card = await rig.Card();
        await rig.Agent(await rig.StageRun(card, "build"), "build");

        var woken = await rig.Red();

        Assert.Equal(BoardWakeBranch.Told, woken.Value.Branch);
        var sent = Assert.Single(rig.Live.Messages);
        Assert.Equal((card, "pr-event", "service:workflow", false), (sent.Card, sent.Source, sent.Actor, sent.MayStart));
        Assert.Contains(BoardWakeRig.Pr, sent.Payload, StringComparison.Ordinal);
        Assert.Contains(BoardWakeRig.Sha, sent.Payload, StringComparison.Ordinal);
        Assert.DoesNotContain(sent.Payload, char.IsControl);   // a terminal takes one line
    }

    // The queue keeps one message per card and key, so a step the engine runs again must ask with the same key and id.
    [Fact]
    public async Task The_same_commit_asks_with_the_same_key_and_another_commit_with_another_one()
    {
        using var rig = await BoardWakeRig.Start();
        await rig.LinkedAgent(await rig.Card());
        var run = await rig.EventRun();

        _ = await rig.Wake(run);
        _ = await rig.Wake(run);
        await rig.End(run, BoardWakeBranch.Told);
        _ = await rig.Red(BoardWakeRig.OtherSha);

        Assert.Equal(3, rig.Live.Messages.Count);
        Assert.Equal("checks:" + BoardWakeRig.Sha, rig.Live.Messages[0].EventKey);
        Assert.Equal((rig.Live.Messages[0].EventKey, rig.Live.Messages[0].Request), (rig.Live.Messages[1].EventKey, rig.Live.Messages[1].Request));
        Assert.NotEqual(rig.Live.Messages[0].EventKey, rig.Live.Messages[2].EventKey, StringComparer.Ordinal);
    }

    [Theory]
    [InlineData("champion")]
    [InlineData("wait_ci")]
    public async Task A_stage_run_that_works_on_the_checks_is_left_alone(string step)
    {
        using var rig = await BoardWakeRig.Start();
        var run = await rig.StageRun(await rig.Card(), step);
        await rig.Agent(run, step);

        var woken = await rig.Red();

        Assert.Equal(BoardWakeBranch.Skip, woken.Value.Branch);
        Assert.False(woken.Value.AskAgain);
        Assert.Empty(rig.Live.Messages);
    }

    [Theory]
    [InlineData("review")]
    [InlineData("diagnose")]   // the 'root-cause' skill
    public async Task An_agent_that_only_reads_is_never_told_to_push_and_the_run_asks_again(string step)
    {
        using var rig = await BoardWakeRig.Start();
        var run = await rig.StageRun(await rig.Card(), step);
        await rig.Agent(run, step);

        var woken = await rig.Red();

        Assert.Equal(BoardWakeBranch.Skip, woken.Value.Branch);
        Assert.True(woken.Value.AskAgain);
        Assert.Empty(rig.Live.Messages);
    }

    [Theory]
    [InlineData("review")]
    [InlineData("diagnose")]
    public async Task The_same_commit_gets_an_agent_once_the_reading_step_is_over(string step)
    {
        using var rig = await BoardWakeRig.Start();
        var stage = await rig.StageRun(await rig.Card(), step);
        var red = await rig.EventRun();
        _ = await rig.Wake(red);
        await rig.EndStage(stage);

        var woken = await rig.Wake(red);

        Assert.Equal(BoardWakeBranch.Start, woken.Value.Branch);
        Assert.False(woken.Value.AskAgain);
    }

    // The run asks for hours, so the pull request can be done by the time somebody is free.
    [Theory]
    [InlineData(PullState.Merged, BoardWakeRig.Sha, PullChecksState.Failing, BoardWakeBranch.Skip)]
    [InlineData(PullState.Closed, BoardWakeRig.Sha, PullChecksState.Failing, BoardWakeBranch.Skip)]
    [InlineData(PullState.Open, BoardWakeRig.OtherSha, PullChecksState.Failing, BoardWakeBranch.Skip)]
    [InlineData(PullState.Open, BoardWakeRig.Sha, PullChecksState.Passing, BoardWakeBranch.Skip)]
    [InlineData(PullState.Open, BoardWakeRig.Sha, PullChecksState.Failing, BoardWakeBranch.Start)]
    public async Task Only_a_commit_that_is_still_the_open_pull_requests_red_head_wakes_an_agent(PullState state, string head, PullChecksState checks, BoardWakeBranch branch)
    {
        using var rig = await BoardWakeRig.Start();
        _ = await rig.Card();
        var pull = rig.OnForge(head);
        pull.State = state;
        pull.ChecksState = checks;

        var woken = await rig.Red();

        Assert.Equal(branch, woken.Value.Branch);
        Assert.False(woken.Value.AskAgain);
    }

    [Theory]
    [InlineData("cancelled", BoardWakeBranch.Skip)]
    [InlineData("timed_out", BoardWakeBranch.Start)]
    public async Task A_head_whose_checks_were_only_cancelled_is_not_red(string conclusion, BoardWakeBranch branch)
    {
        using var rig = await BoardWakeRig.Start();
        _ = await rig.Card();
        var pull = rig.OnForge();
        pull.Checks = new PullChecks(PullChecksState.Failing, BoardWakeRig.Sha, ["build"], Passed: 0, Pending: 0, [new PullCheckRun("build", App: null, conclusion, BoardWakeRig.Sha)]);

        Assert.Equal(branch, (await rig.Red()).Value.Branch);
    }

    [Fact]
    public async Task A_stage_run_between_two_agents_gets_no_second_agent()
    {
        using var rig = await BoardWakeRig.Start();
        _ = await rig.StageRun(await rig.Card(), "build");

        var woken = await rig.Red();

        Assert.Equal(BoardWakeBranch.Skip, woken.Value.Branch);
        Assert.True(woken.Value.AskAgain);
    }

    [Theory]
    [InlineData(BoardWakeBranch.Start, BoardWakeBranch.Skip)]
    [InlineData(BoardWakeBranch.Told, BoardWakeBranch.Skip)]
    [InlineData(BoardWakeBranch.Skip, BoardWakeBranch.Start)]   // nobody was woken, so a check that ends red again still counts
    public async Task A_commit_wakes_an_agent_once(BoardWakeBranch before, BoardWakeBranch now)
    {
        using var rig = await BoardWakeRig.Start();
        _ = await rig.Card();
        await rig.End(await rig.EventRun(), before);

        Assert.Equal(now, (await rig.Red()).Value.Branch);
    }

    [Fact]
    public async Task A_run_finishing_just_before_the_open_runs_read_cannot_wake_the_agent_twice()
    {
        using var rig = await BoardWakeRig.Start();
        await rig.LinkedAgent(await rig.Card());
        var first = await rig.EventRun();
        Assert.Equal(BoardWakeBranch.Told, (await rig.Wake(first)).Value.Branch);
        rig.Cards.Runs.BeforeInFlight = () => rig.End(first, BoardWakeBranch.Told);

        var second = await rig.Red();

        Assert.Equal(BoardWakeBranch.Skip, second.Value.Branch);
        Assert.False(second.Value.AskAgain);
        _ = Assert.Single(rig.Live.Messages);
    }

    [Fact]
    public async Task A_new_commit_wakes_an_agent_again()
    {
        using var rig = await BoardWakeRig.Start();
        _ = await rig.Card();
        await rig.End(await rig.EventRun(), BoardWakeBranch.Start);

        Assert.Equal(BoardWakeBranch.Start, (await rig.Red(BoardWakeRig.OtherSha)).Value.Branch);
    }

    [Fact]
    public async Task Of_two_open_runs_that_ask_the_older_gives_way_and_the_newer_starts_an_agent_after_it()
    {
        using var rig = await BoardWakeRig.Start();
        _ = await rig.Card();
        var first = await rig.EventRun();
        var second = await rig.EventRun(BoardWakeRig.OtherSha);

        var waits = await rig.Wake(second, BoardWakeRig.OtherSha);
        var givesWay = await rig.Wake(first);
        await rig.End(first, BoardWakeBranch.Skip);
        var starts = await rig.Wake(second, BoardWakeRig.OtherSha);

        Assert.Equal((BoardWakeBranch.Skip, true), (waits.Value.Branch, waits.Value.AskAgain));
        Assert.Equal((BoardWakeBranch.Skip, false), (givesWay.Value.Branch, givesWay.Value.AskAgain));
        Assert.Equal(BoardWakeBranch.Start, starts.Value.Branch);
    }

    [Fact]
    public async Task A_run_whose_new_agent_works_on_the_pull_request_keeps_a_later_run_out()
    {
        using var rig = await BoardWakeRig.Start();
        _ = await rig.Card();
        await rig.Left(await rig.EventRun(), BoardWakeBranch.Start);

        var woken = await rig.Red(BoardWakeRig.OtherSha);

        Assert.Equal(BoardWakeBranch.Skip, woken.Value.Branch);
        Assert.False(woken.Value.AskAgain);   // that agent works until the checks are green, also on the commits it pushes
    }

    [Fact]
    public async Task An_agent_that_takes_no_line_now_gets_no_second_agent_and_the_run_asks_again()
    {
        using var rig = await BoardWakeRig.Start();
        await rig.LinkedAgent(await rig.Card());
        rig.Live.Refusal = SindriErrors.WakeAgentUnreachable.With("kept");

        var woken = await rig.Red();

        Assert.Equal((BoardWakeBranch.Skip, true), (woken.Value.Branch, woken.Value.AskAgain));
    }

    [Fact]
    public async Task A_lost_conversation_leaves_the_workflow_to_start_an_agent()
    {
        using var rig = await BoardWakeRig.Start();
        await rig.LinkedAgent(await rig.Card());
        rig.Live.Refusal = SindriErrors.LaunchNoSession.With("lost");

        Assert.Equal(BoardWakeBranch.Start, (await rig.Red()).Value.Branch);
    }

    [Theory]
    [InlineData(false, BoardWakeBranch.Start)]
    [InlineData(null, BoardWakeBranch.Start)]   // the forge still computes: the event said it conflicts
    [InlineData(true, BoardWakeBranch.Skip)]
    public async Task Only_a_pull_request_that_does_not_merge_wakes_for_a_conflict(bool? mergeable, BoardWakeBranch branch)
    {
        using var rig = await BoardWakeRig.Start();
        _ = await rig.Card();
        var pull = rig.OnForge();
        pull.ChecksState = PullChecksState.Passing;
        pull.Mergeable = mergeable;
        pull.BaseSha = "ba5e111";

        Assert.Equal(branch, (await rig.Conflict()).Branch);
    }

    [Fact]
    public async Task A_conflict_wakes_once_per_head_and_base()
    {
        using var rig = await BoardWakeRig.Start();
        _ = await rig.Card();
        var pull = rig.OnForge();
        pull.Mergeable = false;
        pull.BaseSha = "ba5e111";
        rig.Forge.BranchChecks[pull.Base] = [new BranchCommitChecks("ba5e111", [])];

        var first = await rig.Conflict();
        var same = await rig.Conflict();
        rig.Forge.BranchChecks[pull.Base] = [new BranchCommitChecks("ba5e222", [])];
        var moved = await rig.Conflict();

        Assert.Equal((BoardWakeBranch.Start, BoardWakeBranch.Skip, BoardWakeBranch.Start), (first.Branch, same.Branch, moved.Branch));
    }

    [Fact]
    public async Task A_conflict_against_a_newer_base_branch_wakes_again_even_when_pull_base_sha_stays()
    {
        using var rig = await BoardWakeRig.Start();
        _ = await rig.Card();
        var pull = rig.OnForge();
        pull.Mergeable = false;
        pull.BaseSha = "ba5e111";
        rig.Forge.BranchChecks[pull.Base] = [new BranchCommitChecks("ba5e111", [])];

        var first = await rig.Conflict();
        rig.Forge.BranchChecks[pull.Base] = [new BranchCommitChecks("ba5e222", [])];
        var moved = await rig.Conflict();

        Assert.Equal((BoardWakeBranch.Start, BoardWakeBranch.Start), (first.Branch, moved.Branch));
    }

    [Fact]
    public async Task A_newer_conflict_drops_an_older_waiting_conflict_line()
    {
        using var rig = await BoardWakeRig.Start();
        var card = await rig.Card();
        rig.Live.HasAgent = true;
        rig.Live.Refusal = SindriErrors.WakeAgentUnreachable.With("busy");
        var pull = rig.OnForge();
        pull.Mergeable = false;
        rig.Forge.BranchChecks[pull.Base] = [new BranchCommitChecks("ba5e111", [])];

        _ = await rig.Conflict();
        rig.Forge.BranchChecks[pull.Base] = [new BranchCommitChecks("ba5e222", [])];
        _ = await rig.Conflict();

        var waiting = (await rig.Wakes.Open(card, TestContext.Current.CancellationToken)).Value;
        var kept = Assert.Single(waiting);
        Assert.Equal($"conflict:{BoardWakeRig.Sha}:ba5e222", kept.EventKey);
    }

    [Fact]
    public async Task A_closed_pull_request_ends_a_conflict_ask_without_reading_the_base_branch()
    {
        using var rig = await BoardWakeRig.Start();
        _ = await rig.Card();
        var pull = rig.OnForge();
        pull.Mergeable = false;
        pull.State = PullState.Closed;

        var woken = await rig.Conflict();

        Assert.Equal((BoardWakeBranch.Skip, false), (woken.Branch, woken.AskAgain));
        Assert.DoesNotContain("BranchHead", rig.Forge.Calls, StringComparer.Ordinal);
    }

    [Fact]
    public async Task A_conflict_ask_skips_and_asks_again_when_the_base_branch_cannot_be_read()
    {
        using var rig = await BoardWakeRig.Start();
        var card = await rig.Card();
        var pull = rig.OnForge();
        pull.Mergeable = false;

        var woken = await rig.Conflict();

        Assert.Equal((BoardWakeBranch.Skip, true), (woken.Branch, woken.AskAgain));
        Assert.Empty((await rig.Wakes.Open(card, TestContext.Current.CancellationToken)).Value);
    }

    [Fact]
    public async Task A_red_check_run_and_a_conflict_run_that_are_both_open_take_turns()
    {
        using var rig = await BoardWakeRig.Start();
        _ = await rig.Card();
        rig.RedAndConflicting();
        rig.Live.HasAgent = true;
        var conflict = await rig.ConflictRun();
        rig.Later();
        var red = await rig.EventRun();

        var newer = (await rig.Wake(red)).Value;
        var older = (await rig.WakeConflict(conflict)).Value;
        await rig.End(conflict, older.Branch);
        var after = (await rig.Wake(red)).Value;

        Assert.Equal((BoardWakeBranch.Skip, true), (newer.Branch, newer.AskAgain));
        Assert.Equal((BoardWakeBranch.Told, BoardWakeBranch.Told), (older.Branch, after.Branch));
        Assert.Equal(2, rig.Live.Messages.Count);
    }

    [Fact]
    public async Task A_run_of_the_other_workflow_that_already_woke_somebody_is_waited_for()
    {
        using var rig = await BoardWakeRig.Start();
        _ = await rig.Card();
        rig.RedAndConflicting();
        var conflict = await rig.ConflictRun();
        rig.Later();
        await rig.Left(await rig.EventRun(), BoardWakeBranch.Start);

        var woken = (await rig.WakeConflict(conflict)).Value;

        Assert.Equal((BoardWakeBranch.Skip, true), (woken.Branch, woken.AskAgain));
    }

    [Theory]
    [InlineData("wait_ci", true)]
    [InlineData("champion", false)]
    public async Task A_conflict_waits_while_the_cards_run_waits_on_the_pull_request(string step, bool asksAgain)
    {
        using var rig = await BoardWakeRig.Start();
        _ = await rig.StageRun(await rig.Card(), step);
        rig.RedAndConflicting();

        var woken = await rig.Conflict();

        Assert.Equal((BoardWakeBranch.Skip, asksAgain), (woken.Branch, woken.AskAgain));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_card_in_the_last_column_is_left_alone(bool conflict)
    {
        using var rig = await BoardWakeRig.Start();
        await rig.Finish(await rig.Card());
        rig.RedAndConflicting();
        rig.Live.HasAgent = true;

        var woken = conflict ? await rig.Conflict() : (await rig.Red()).Value;

        Assert.Equal((BoardWakeBranch.Skip, false), (woken.Branch, woken.AskAgain));
        Assert.Empty(rig.Live.Messages);
    }
}
