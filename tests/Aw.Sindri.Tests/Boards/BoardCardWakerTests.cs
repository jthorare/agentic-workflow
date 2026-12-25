using Aw.Kernel.Testing;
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
        var sent = Assert.Single(rig.Replies.Sent);
        Assert.Equal(card.Value, sent.Card);
        Assert.Contains(BoardWakeRig.Pr, sent.Text, StringComparison.Ordinal);
        Assert.Contains(BoardWakeRig.Sha, sent.Text, StringComparison.Ordinal);
        Assert.DoesNotContain(sent.Text, char.IsControl);   // a terminal takes one line
    }

    // The reply path never sends one id twice, so a step the engine runs again must ask with the same id.
    [Fact]
    public async Task The_runs_agent_is_told_though_a_person_linked_one_of_their_own()
    {
        using var rig = await BoardWakeRig.Start();
        var card = await rig.Card();
        _ = rig.OnForge();
        await rig.Agent(await rig.StageRun(card, "wait_ci"), "wait_ci");
        await rig.PersonsAgent(card);

        _ = await rig.Red();

        var runs = await rig.Destination(card, automatic: true);
        Assert.NotEqual(await rig.Destination(card, automatic: false), runs);
        Assert.Equal(runs, Assert.Single(rig.Replies.Sent).ExpectedTarget);
    }

    [Fact]
    public async Task The_same_run_asks_with_the_same_reply_id_and_another_run_with_another_one()
    {
        using var rig = await BoardWakeRig.Start();
        await rig.LinkedAgent(await rig.Card());
        var run = await rig.EventRun();

        _ = await rig.Wake(run);
        _ = await rig.Wake(run);
        await rig.End(run, BoardWakeBranch.Told);
        _ = await rig.Red(BoardWakeRig.OtherSha);

        Assert.Equal(3, rig.Replies.Sent.Count);
        Assert.Equal(rig.Replies.Sent[0].Reply, rig.Replies.Sent[1].Reply);
        Assert.NotEqual(rig.Replies.Sent[0].Reply, rig.Replies.Sent[2].Reply, StringComparer.Ordinal);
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
        Assert.Empty(rig.Replies.Sent);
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
        Assert.Empty(rig.Replies.Sent);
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
        _ = Assert.Single(rig.Replies.Sent);
    }

    [Fact]
    public async Task An_uncertain_send_fails_the_wake_and_names_the_reserved_reply()
    {
        using var rig = await BoardWakeRig.Start();
        await rig.LinkedAgent(await rig.Card());
        rig.Replies.Outcome = "uncertain";

        var woken = await rig.Red();

        Assert.True(woken.IsError);
        Assert.Contains(Assert.Single(rig.Replies.Sent).Reply, woken.Error.Message, StringComparison.Ordinal);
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
    public async Task An_agent_whose_terminal_takes_no_input_fails_the_step_and_starts_no_second_agent()
    {
        using var rig = await BoardWakeRig.Start();
        await rig.LinkedAgent(await rig.Card());
        rig.Terminal.TakesInput = false;

        var woken = await rig.Red();

        Assert.True(woken.IsError);
        Assert.Empty(rig.Replies.Sent);
    }
}
