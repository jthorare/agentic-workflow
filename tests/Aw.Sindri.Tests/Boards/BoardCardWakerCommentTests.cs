using Aw.Kernel.Testing;
using Aw.Sindri.Core.Forge;
using Aw.Sindri.Core.Graph.Blocks;

namespace Aw.Sindri.Tests.Boards;

/// <summary>Who works on a new comment of a card's pull request (issue 6003): the card's own agent, else the workflow's, as before.</summary>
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

    [Fact]
    public async Task A_comment_on_a_pull_request_without_a_card_starts_an_agent_as_before()
    {
        using var rig = await BoardWakeRig.Start();

        Assert.Equal(BoardWakeBranch.Start, (await rig.Comment()).Value.Branch);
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

    // the new agent may have read the threads already, so this comment is asked about again and never dropped
    [Fact]
    public async Task A_comment_waits_for_the_agent_that_an_earlier_run_started()
    {
        using var rig = await BoardWakeRig.Start();
        _ = await rig.Card();
        await rig.Left(await rig.CommentRun(), BoardWakeBranch.Start);

        var woken = await rig.Comment(delivery: "d2");

        Assert.Equal((BoardWakeBranch.Skip, true), (woken.Value.Branch, woken.Value.AskAgain));
    }
}
