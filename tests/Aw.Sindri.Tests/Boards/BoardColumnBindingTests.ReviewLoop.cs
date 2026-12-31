using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.NeedsYou;
using Aw.Sindri.Core.Views;
using Aw.Sindri.Features.Boards;

namespace Aw.Sindri.Tests.Boards;

/// <summary>Two columns that send a card to each other a counted number of times: In Review and Drafts stand for Review and Address review.</summary>
public sealed partial class BoardColumnBindingTests
{
    private const string Reviewing = "In Review";
    private const string Addressing = "Drafts";

    [Fact, Trait("Lane", "unit")]
    public async Task Two_review_columns_with_a_limit_of_three_go_round_three_times_and_then_stop()
    {
        var (rig, card) = await ReviewLoop(reviewing: 3, addressing: 3);

        await RunAll(rig);

        // the person's entry into In Review, then each column three times on its own
        Assert.Equal(7, rig.Starter.Started.Count);
        var stopped = (await rig.Harness.Detail(card)).Card;
        Assert.Equal((Reviewing, BoardAutoMoveReasons.ChainStopped), (stopped.Column, stopped.AutoMove?.Reason));
        Assert.Contains("went through Drafts 3 times on its own", stopped.AutoMove!.Text, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_persons_move_after_the_stop_gives_the_review_loop_three_new_rounds()
    {
        var (rig, card) = await ReviewLoop(reviewing: 3, addressing: 3);
        await RunAll(rig);

        await HumanMove(rig, card, "To Do");
        await HumanMove(rig, card, Reviewing);
        await RunAll(rig, from: 7);

        Assert.Equal(14, rig.Starter.Started.Count);
        Assert.Equal(BoardAutoMoveReasons.ChainStopped, (await rig.Harness.Detail(card)).Card.AutoMove?.Reason);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_stopped_loop_is_a_row_in_needs_you_until_a_person_moves_the_card()
    {
        var (rig, card) = await ReviewLoop(reviewing: 3, addressing: 3);
        await RunAll(rig);

        var row = Assert.Single(await NeedsYou(rig));
        Assert.Equal(("Fix crash", $"card/{BoardCardsHarness.Bugs.Value}/{card.Value}"), (row.Title, row.Open.Route));
        Assert.Contains("3 times", row.Reason, StringComparison.Ordinal);

        await HumanMove(rig, card, "To Do");
        Assert.Empty(await NeedsYou(rig));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task An_archived_board_asks_for_nothing_and_a_restored_one_asks_again()
    {
        var (rig, _) = await ReviewLoop(reviewing: 3, addressing: 3);
        await RunAll(rig);
        var before = Assert.Single(await NeedsYou(rig));

        await Record(rig, EventTypes.BoardArchived, new BoardArchived(BoardCardsHarness.Bugs));
        Assert.Empty(await NeedsYou(rig));

        await Record(rig, EventTypes.BoardArchived, new BoardArchived(BoardCardsHarness.Bugs, Archived: false));
        var after = Assert.Single(await NeedsYou(rig));
        Assert.Equal((before.Id, before.Reason, before.Since), (after.Id, after.Reason, after.Since));
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("hands-off")]
    [InlineData("archived")]
    [InlineData("reopened")]
    [InlineData("removed")]
    [InlineData("column started")]
    [InlineData("another reason")]
    public async Task The_row_of_a_stopped_card_goes_with_the_sentence_on_the_card(string what)
    {
        var (rig, card) = await ReviewLoop(reviewing: 3, addressing: 3);
        await RunAll(rig);
        _ = Assert.Single(await NeedsYou(rig));
        var version = (await rig.Harness.Detail(card)).Card.Version + 1;

        await (what switch
        {
            "hands-off" => Record(rig, EventTypes.BoardCardFlagsSet, new BoardCardFlagsSet(card, HandsOff: true, version)),
            "archived" => Record(rig, EventTypes.BoardCardArchiveSet, new BoardCardArchiveSet(card, Archived: true, version)),
            "reopened" => Record(rig, EventTypes.BoardCardReopened, new BoardCardReopened(card, "To Do", "it broke again", RevertPr: null, version)),
            "removed" => Record(rig, EventTypes.BoardCardRemoved, new BoardCardRemoved(card)),
            "column started" => Record(rig, EventTypes.BoardColumnStarted, new BoardColumnStarted(card, 1, [new BoardColumnSkill("review")], "req-1")),
            _ => Record(rig, EventTypes.BoardBindingSettled, new BoardBindingSettled(card, Moved: false, BoardAutoMoveReasons.WorkflowBusy, Reviewing)),
        });

        Assert.Empty(await NeedsYou(rig));
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData(1, 2, 0)]
    [InlineData(2, 2, 1)]
    [InlineData(1, 1, 1)]
    public async Task Only_a_report_about_the_cards_own_stay_takes_the_row_away(long reported, int position, int left)
    {
        var (rig, card) = await ReviewLoop(reviewing: 3, addressing: 3);
        await Record(rig, EventTypes.BoardColumnStarted, new BoardColumnStarted(card, 1, [new BoardColumnSkill("review"), new BoardColumnSkill("prChampion")], "req-1") { Position = 2 });
        await Record(rig, EventTypes.BoardBindingSettled, new BoardBindingSettled(card, Moved: false, BoardAutoMoveReasons.ChainStopped, Reviewing));
        _ = Assert.Single(await NeedsYou(rig));

        await Record(rig, EventTypes.BoardColumnReported, new BoardColumnReported(card, reported, position, ColumnReport.Done));

        Assert.Equal(left, (await NeedsYou(rig)).Count);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_session_that_moves_the_card_between_skill_columns_with_a_limit_is_stopped_at_the_fourth_entry()
    {
        var rig = await Rig.Start();
        foreach (var column in (string[])[Reviewing, Addressing])
        {
            _ = (await rig.Bindings.Save(new SaveBoardBindingRequest(BoardCardsHarness.Bugs.Value, column, BoardBindingRules.EventEnter, Workflow: null, Skills: [new BoardColumnSkill("review")], MaxAutoEntries: 3), Token)).Value;
        }

        await rig.CatchUp();
        var card = (await rig.AddCard(BoardCardsHarness.Bugs, "To Do", "Fix crash", "ENG-12")).Id;
        await HumanMove(rig, card, Reviewing);
        for (var round = 0; round < 4; round++)
        {
            await Move(rig, card, Addressing, rig.Harness.Boards.Session);
            await Move(rig, card, Reviewing, rig.Harness.Boards.Session);
        }

        Assert.Equal(7, rig.Columns.Sent.Count);
        Assert.Equal(BoardAutoMoveReasons.ChainStopped, (await rig.Harness.Detail(card)).Card.AutoMove?.Reason);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData(null, 3)]
    [InlineData(3, null)]
    [InlineData(1, 3)]
    public async Task A_circle_with_a_column_that_has_no_limit_above_one_is_still_refused(int? first, int? second)
    {
        var rig = await Rig.Start();
        _ = (await rig.Bindings.Save(Counted(Reviewing, Addressing, first), Token)).Value;

        var closed = await rig.Bindings.Save(Counted(Addressing, Reviewing, second), Token);

        Assert.Equal(SindriErrors.BoardBindingLoop.Code, closed.Error.Code);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Taking_the_limit_off_one_column_of_a_counted_loop_is_refused()
    {
        var (rig, _) = await ReviewLoop(reviewing: 3, addressing: 3);

        var uncounted = await rig.Bindings.Save(Counted(Addressing, Reviewing, max: null), Token);

        Assert.Equal(SindriErrors.BoardBindingLoop.Code, uncounted.Error.Code);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_second_circle_through_a_counted_column_is_refused_when_its_own_other_column_has_no_limit()
    {
        var (rig, _) = await ReviewLoop(reviewing: 3, addressing: 3);
        Saved(await rig.Bindings.Save(Counted(Reviewing, "Done", max: 3) with { Id = "bnd_to-done" }, Token));

        var closed = await rig.Bindings.Save(Counted("Done", Reviewing, max: null), Token);

        Assert.Equal(SindriErrors.BoardBindingLoop.Code, closed.Error.Code);
        Assert.Contains("Done -> In Review -> Done", closed.Error.Message, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task An_exit_rule_that_leads_a_counted_loop_through_a_column_with_no_limit_is_a_circle()
    {
        var rig = await Rig.Start();
        Saved(await rig.Bindings.Save(Counted(Addressing, Reviewing, max: 3), Token));
        Saved(await rig.Bindings.Save(Leaves(Addressing, "Done"), Token));
        Saved(await rig.Bindings.Save(Counted("Done", Reviewing, max: null), Token));

        var closed = await rig.Bindings.Save(Counted(Reviewing, Addressing, max: 3), Token);

        Assert.Equal(SindriErrors.BoardBindingLoop.Code, closed.Error.Code);
        Assert.Contains("Done", closed.Error.Message, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_counted_loop_is_not_named_as_a_circle()
    {
        var (rig, _) = await ReviewLoop(reviewing: 3, addressing: 3);

        Assert.Empty(BoardBindingCircles.Sentences((await rig.Bindings.List(BoardCardsHarness.Bugs, Token)).Value));
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData(0, BoardBindingRules.EventEnter)]
    [InlineData(6, BoardBindingRules.EventEnter)]
    [InlineData(3, BoardBindingRules.EventExit)]
    public async Task A_limit_outside_one_to_five_or_on_a_rule_that_is_not_enter_is_refused(int max, string on)
    {
        var rig = await Rig.Start();

        var refused = await rig.Bindings.Save(Counted(Reviewing, "Done", max) with { Event = on }, Token);

        Assert.Equal(SindriErrors.InvalidInput.Code, refused.Error.Code);
        Assert.Contains("maxAutoEntries", refused.Error.Message, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_paused_rule_does_not_lift_the_limit_of_its_column()
    {
        var (rig, card, _) = await AutoMoveRig();
        var counted = (await rig.Bindings.Save(new SaveBoardBindingRequest(BoardCardsHarness.Bugs.Value, "In Progress", BoardBindingRules.EventEnter, Workflow: null, Skills: [new BoardColumnSkill("review")], MaxAutoEntries: 3), Token)).Value.Binding;
        _ = (await rig.Bindings.SetState(State(counted, paused: true), Token)).Value;
        await rig.CatchUp();

        foreach (var column in (string[])["To Do", "In Progress", "To Do", "In Progress"])
        {
            await Move(rig, card.Id, column, rig.Harness.Boards.Session);
        }

        Assert.Equal(BoardAutoMoveReasons.ChainStopped, (await rig.Harness.Detail(card.Id)).Card.AutoMove?.Reason);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_new_revision_of_the_workflow_keeps_the_limit()
    {
        var (rig, _) = await ReviewLoop(reviewing: 3, addressing: 3);
        await rig.CatchUp();

        _ = (await rig.Bindings.RefreshForWorkflow(Core.Graph.Ids.WorkflowSlug.From("bug-to-pr"), 2, "sha256:next", Token)).Value;
        await rig.CatchUp();

        Assert.All((await rig.Bindings.List(BoardCardsHarness.Bugs, Token)).Value, static b => Assert.Equal((2, 3), (b.WorkflowRevision, b.MaxAutoEntries)));
    }

    private static SaveBoardBindingRequest Counted(string column, string destination, int? max) =>
        Enter(column, destination) with { MaxAutoEntries = max };

    // Auto-move on, In Review and Drafts send a card to each other, and a person put a card into In Review
    private static async Task<(Rig Rig, BoardCardId Card)> ReviewLoop(int reviewing, int addressing)
    {
        var rig = await Rig.Start();
        Saved(await rig.Bindings.Save(Counted(Reviewing, Addressing, reviewing), Token));
        Saved(await rig.Bindings.Save(Counted(Addressing, Reviewing, addressing), Token));
        _ = (await rig.Bindings.SetAutoMove(new SetBoardSettingsRequest(BoardCardsHarness.Bugs.Value, AutoMove: true), Token)).Value;
        var card = await rig.AddCard(BoardCardsHarness.Bugs, "To Do", "Fix crash", "ENG-12");
        await HumanMove(rig, card.Id, Reviewing);
        return (rig, card.Id);
    }

    private static async Task Record<T>(Rig rig, string type, T payload)
        where T : class
    {
        await rig.Harness.Record(type, payload, $"test:{type}:{payload}");
        await rig.CatchUp();
    }

    private static void Saved(Result<BoardBindingResponse> saved) => Assert.True(saved.IsSuccess, saved.IsError ? saved.Error.Message : null);

    // every run succeeds, also the ones that an ended run starts; 40 stands for a loop that never ends
    private static async Task RunAll(Rig rig, int from = 0)
    {
        for (var ended = from; ended < rig.Starter.Started.Count && ended < 40; ended++)
        {
            var run = rig.Starter.Started[ended].RunId;
            await End(rig, run, WorkflowRunStatus.Succeeded);
            Assert.True((await rig.Outcomes.Settle(run, Token)).IsSuccess);
            await rig.CatchUp();
        }
    }

    private static async Task<IReadOnlyList<NeedsYouRow>> NeedsYou(Rig rig) =>
        [.. (await rig.Harness.Boards.Views.Views.List<NeedsYouRowRecord>(ViewNames.NeedsYou, Token)).Value.Select(static r => r.Row)];
}
