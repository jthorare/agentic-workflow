using Aw.Kernel.Testing;
using Aw.Sindri.Core.Forge;
using Aw.Sindri.Core.Graph.Blocks;

namespace Aw.Sindri.Tests.Boards;

/// <summary>Who works on a new comment of a card's pull request (issue 6003): the card's own agent, and no new one when it has none.</summary>
[Lane(TestLane.Unit)]
public sealed class BoardCardWakerCommentTests
{
    // a comment asks for work whatever the checks or the head say
    [Fact]
    public async Task A_comment_reaches_the_cards_agent_when_the_checks_pass()
    {
        using var rig = await BoardWakeRig.Start();
        await rig.LinkedAgent(await rig.Card());
        rig.OnForge(BoardWakeRig.OtherSha).ChecksState = PullChecksState.Passing;

        var woken = await rig.Comment();

        Assert.Equal((BoardWakeBranch.Told, "comment:d1"), (woken.Value.Branch, woken.Value.EventKey));
    }

    [Theory]
    [InlineData(PullState.Closed)]
    [InlineData(PullState.Merged)]
    public async Task A_comment_on_a_pull_request_that_is_not_open_wakes_nobody(PullState state)
    {
        using var rig = await BoardWakeRig.Start();
        await rig.LinkedAgent(await rig.Card());
        rig.OnForge().State = state;

        Assert.Equal(BoardWakeBranch.Skip, (await rig.Comment()).Value.Branch);
        Assert.Empty(rig.Live.Messages);
    }

    // a new agent would not be told whose comments to act on, nor to mark its replies, so a comment starts none
    [Theory]
    [InlineData(false, "no card holds this pull request")]
    [InlineData(true, "no agent of the card")]
    public async Task A_comment_starts_no_new_agent_and_says_why(bool card, string why)
    {
        using var rig = await BoardWakeRig.Start();
        if (card)
        {
            _ = await rig.Card();
        }

        var woken = await rig.Comment();

        Assert.Equal((BoardWakeBranch.Skip, false), (woken.Value.Branch, woken.Value.AskAgain));
        Assert.Contains(why, woken.Value.Reason, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_comment_on_a_card_in_the_last_column_wakes_nobody()
    {
        using var rig = await BoardWakeRig.Start();
        var card = await rig.Card();
        await rig.LinkedAgent(card);
        await rig.Finish(card);

        Assert.Equal(BoardWakeBranch.Skip, (await rig.Comment()).Value.Branch);
    }

    [Theory]
    [InlineData("champion", true)]   // the step may be past the threads already, so the comment is not dropped
    [InlineData("wait_ci", true)]
    public async Task A_comment_waits_or_gives_way_while_the_cards_run_is_on_the_pull_request(string step, bool asksAgain)
    {
        using var rig = await BoardWakeRig.Start();
        var card = await rig.Card();
        _ = await rig.StageRun(card, step);

        var woken = await rig.Comment();

        Assert.Equal((BoardWakeBranch.Skip, asksAgain), (woken.Value.Branch, woken.Value.AskAgain));
    }

    [Fact]
    public async Task An_earlier_comment_that_told_the_agent_does_not_stop_the_next_one()
    {
        using var rig = await BoardWakeRig.Start();
        await rig.LinkedAgent(await rig.Card());
        await rig.End(await rig.CommentRun(), BoardWakeBranch.Told);
        var open = await rig.CommentRun();
        await rig.Left(open, BoardWakeBranch.Told);

        Assert.Equal(BoardWakeBranch.Told, (await rig.Comment(delivery: "d2")).Value.Branch);
    }

    // an agent's own reply wakes nobody, so no run may give way to it
    [Fact]
    public async Task A_comment_does_not_give_way_to_the_run_of_an_agents_own_reply()
    {
        using var rig = await BoardWakeRig.Start();
        await rig.LinkedAgent(await rig.Card());
        var mine = await rig.CommentRun();
        _ = await rig.CommentRun("Done.\n<!-- sindri-agent -->");

        Assert.Equal(BoardWakeBranch.Told, (await rig.Comment(mine)).Value.Branch);
    }

    // a red check and a conflict stop the card, so they never wait behind a comment that is still open
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_comment_run_that_is_open_holds_up_no_red_check_and_no_conflict(bool conflict)
    {
        using var rig = await BoardWakeRig.Start();
        await rig.LinkedAgent(await rig.Card());
        if (conflict)
        {
            rig.RedAndConflicting();
        }

        await rig.Left(await rig.CommentRun(), BoardWakeBranch.Skip);
        rig.Later();

        var woken = conflict ? await rig.Conflict() : (await rig.Red()).Value;

        Assert.Equal(BoardWakeBranch.Told, woken.Branch);
    }

    // such a run may hold an agent that pushes to the branch, so the card's agent is not told beside it
    [Theory]
    [InlineData("run_skill", false)]
    [InlineData("run_skill", true)]
    [InlineData("run_workflow", false)]
    [InlineData("run_workflow", true)]
    [InlineData("run_agent", false)]
    [InlineData("run_agent", true)]
    [InlineData("a_step_nobody_listed", false)]
    [InlineData("a_step_nobody_listed", true)]
    public async Task A_red_check_and_a_conflict_wait_for_a_comment_run_that_can_start_an_agent(string step, bool conflict)
    {
        using var rig = await BoardWakeRig.Start();
        await rig.LinkedAgent(await rig.Card());
        if (conflict)
        {
            rig.RedAndConflicting();
        }

        _ = await rig.CommentRunWithStep(step);
        rig.Later();

        var woken = conflict ? await rig.Conflict() : (await rig.Red()).Value;

        Assert.Equal((BoardWakeBranch.Skip, true), (woken.Branch, woken.AskAgain));
        Assert.Contains("still open for this pull request", woken.Reason, StringComparison.Ordinal);
    }

    // one waiting line covers many comments, so a comment waits for no run of its own workflow
    [Fact]
    public async Task A_comment_does_not_wait_for_an_older_comments_run()
    {
        using var rig = await BoardWakeRig.Start();
        await rig.LinkedAgent(await rig.Card());
        _ = await rig.CommentRun();

        Assert.Equal(BoardWakeBranch.Told, (await rig.Comment(delivery: "d2")).Value.Branch);
    }
}
