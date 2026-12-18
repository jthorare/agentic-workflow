using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Tests.Boards;

/// <summary>
/// Who may settle a card (boards spec REQ-10, PR 5): only a live run of the active revision the owner activated, started by the merge of the card's own PR or by the owner for this card. Every refusal is
/// SND-AUTH-002 and leaves the worktree on disk and the card where it was.
/// </summary>
[Lane(TestLane.Integration)]
public sealed class BoardSettleTrustBoundaryTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_merge_of_the_cards_pr_settles_it_on_a_revision_the_owner_activated()
    {
        using var rig = await BoardSettleRig.Start();
        await rig.Activate();

        await Settles(rig, static _ => BoardSettleRig.PullEvent());
    }

    [Fact]
    public async Task The_owners_start_for_the_card_settles_it()
    {
        using var rig = await BoardSettleRig.Start();
        await rig.Activate("human:ui");

        await Settles(rig, static card => BoardSettleRig.ManualStart(card, "human:ui"));
    }

    [Fact]
    public async Task The_owners_re_run_of_a_merge_run_settles_it()
    {
        using var rig = await BoardSettleRig.Start();
        await rig.Activate();

        await Settles(rig, static _ => BoardSettleRig.Rerun(BoardSettleRig.PullEvent(), "human:cli"));
    }

    [Fact]
    public async Task A_draft_nobody_activated_is_refused()
    {
        using var rig = await BoardSettleRig.Start();

        await Refuses(rig, static _ => BoardSettleRig.PullEvent());
    }

    [Theory]
    [InlineData("service:setup")]
    [InlineData("session:launch:LCH-00000000000000000000000000000001")]
    public async Task A_revision_somebody_else_activated_is_refused(string by)
    {
        using var rig = await BoardSettleRig.Start();
        await rig.Activate(by);

        await Refuses(rig, static _ => BoardSettleRig.PullEvent());
    }

    [Fact]
    public async Task The_newest_activation_counts_not_an_older_one_by_the_owner()
    {
        using var rig = await BoardSettleRig.Start();
        await rig.Activate();
        await rig.Activate("service:setup");

        await Refuses(rig, static _ => BoardSettleRig.PullEvent());
    }

    [Fact]
    public async Task An_active_revision_with_no_recorded_activation_is_refused()
    {
        using var rig = await BoardSettleRig.Start();
        _ = (await rig.Cards.Workflows.Activate(CardGateRig.Workflow, 1, Token)).Value;

        await Refuses(rig, static _ => BoardSettleRig.PullEvent());
    }

    [Fact]
    public async Task A_paused_workflow_is_refused()
    {
        using var rig = await BoardSettleRig.Start();
        await rig.Activate();
        _ = (await rig.Cards.Workflows.Pause(CardGateRig.Workflow, Token)).Value;

        await Refuses(rig, static _ => BoardSettleRig.PullEvent());
    }

    [Fact]
    public async Task A_test_run_is_refused()
    {
        using var rig = await BoardSettleRig.Start();
        await rig.Activate();

        await Refuses(rig, static _ => BoardSettleRig.PullEvent(), WorkflowRunMode.Test);
    }

    /// <summary>The stand-in for "bound to a board" (issue 5248): a run nothing ties to the card.</summary>
    /// <param name="start">How the run started.</param>
    /// <returns>The test.</returns>
    [Theory]
    [InlineData("a session's start")]
    [InlineData("the owner's start for another card")]
    [InlineData("a workflow call")]
    [InlineData("a schedule")]
    [InlineData("the merge of another pr")]
    [InlineData("a close of the pr")]
    [InlineData("a session's re-run")]
    [InlineData("the owner's re-run of a session's start")]
    [InlineData("a payload that claims the merge")]
    public async Task A_run_nothing_recorded_ties_to_the_card_is_refused(string start)
    {
        using var rig = await BoardSettleRig.Start();
        await rig.Activate();

        await Refuses(rig, card => Trigger(start, card));
    }

    private static string Trigger(string start, BoardCardId card) => start switch
    {
        "a session's start" => BoardSettleRig.ManualStart(card, "session:mcp"),
        "the owner's start for another card" => BoardSettleRig.ManualStart(BoardCardId.From("card-other")),
        "a workflow call" => "{\"kind\":\"workflow_call\",\"parentRun\":\"web@1:1\",\"by\":\"workflow:web\",\"cardId\":\"" + card.Value + "\"}",
        "a schedule" => "{\"kind\":\"schedule\"}",
        "the merge of another pr" => BoardSettleRig.PullEvent(BoardSettleRig.OtherPr),
        "a close of the pr" => BoardSettleRig.PullEvent(kind: "github.pr.closed"),
        "a session's re-run" => BoardSettleRig.Rerun(BoardSettleRig.PullEvent(), "session:cli"),
        "the owner's re-run of a session's start" => BoardSettleRig.Rerun(BoardSettleRig.ManualStart(card, "session:cli"), "human:cli"),
        "a payload that claims the merge" => "{\"kind\":\"manual\",\"payload\":" + BoardSettleRig.PullEvent() + ",\"by\":\"session:mcp\"}",
        _ => throw new ArgumentOutOfRangeException(nameof(start), start, "no such start"),
    };

    private static async Task Settles(BoardSettleRig rig, Func<BoardCardId, string> trigger)
    {
        var card = await rig.Card();
        var tree = await rig.Tree();
        var run = await rig.Run(trigger(card));

        var settled = await rig.Settle(run, card);

        Assert.True(settled.IsSuccess, settled.IsError ? settled.Error.Message : null);
        Assert.False(Directory.Exists(tree.Path));
        Assert.Equal("Done", await rig.Column(card));
    }

    private static async Task Refuses(BoardSettleRig rig, Func<BoardCardId, string> trigger, string mode = WorkflowRunMode.Live)
    {
        var card = await rig.Card();
        var tree = await rig.Tree();
        var run = await rig.Run(trigger(card), mode);
        var before = await rig.Column(card);

        var refused = await rig.Settle(run, card);

        Assert.True(refused.IsError);
        Assert.Equal(SindriErrors.AuthRefused.Code, refused.Error.Code);
        Assert.True(Directory.Exists(tree.Path));
        _ = Assert.Single(await rig.Trees.Registry.List(Token));
        Assert.Equal(before, await rig.Column(card));
        Assert.Equal(0, rig.Moves);
    }
}
