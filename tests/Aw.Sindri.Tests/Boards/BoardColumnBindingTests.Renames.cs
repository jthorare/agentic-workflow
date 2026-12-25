using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Views;
using Aw.Sindri.Features.Boards;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.Boards;

/// <summary>A renamed column (issue 6105): the card moves on by itself as before, and what compares a card's history with its column sees one column, not two.</summary>
public sealed partial class BoardColumnBindingTests
{
    [Fact, Trait("Lane", "unit")]
    public async Task A_card_whose_columns_are_renamed_during_a_run_still_moves_on()
    {
        var (rig, card, run) = await AutoMoveRig();
        await RenameColumns(rig, ("In Progress", "Building"), ("In Review", "QA"));
        await End(rig, run, WorkflowRunStatus.Succeeded);

        Assert.True((await rig.Outcomes.Settle(run, Token)).Value);
        await rig.CatchUp();

        Assert.Equal("QA", (await rig.Harness.Detail(card.Id)).Card.Column);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_circle_of_workflows_still_stops_when_a_column_in_it_is_renamed()
    {
        var (rig, card, first) = await AutoMoveRig();
        var binding = Assert.Single((await rig.Bindings.List(BoardCardsHarness.Bugs, Token)).Value);
        await SaveUnchecked(rig, binding, "bnd_back-again", "In Review", "In Progress");
        await Succeed(rig, first);   // on to In Review by itself
        await Succeed(rig, rig.Starter.Started[^1].RunId);   // and back to In Progress
        await RenameColumns(rig, ("In Review", "QA"));

        await Succeed(rig, rig.Starter.Started[^1].RunId);

        var stopped = (await rig.Harness.Detail(card.Id)).Card;
        Assert.Equal(("In Progress", BoardAutoMoveReasons.ChainStopped), (stopped.Column, stopped.AutoMove?.Reason));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_renamed_column_takes_the_card_history_along()
    {
        var (rig, card, _) = await AutoMoveRig();

        await RenameColumns(rig, ("In Progress", "Building"));

        var lines = (await rig.Harness.Boards.Views.Views.Where<BoardCardHistoryRow>(ViewNames.BoardCardHistory, ViewColumn.Card, card.Id.Value, Token)).Value;
        Assert.Equal(["To Do", "Building"], lines.Where(static l => l.Column is not null).OrderBy(static l => l.Sequence).Select(static l => l.Column!), StringComparer.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_workflow_starts_for_a_card_that_has_not_moved_since_its_column_was_renamed()
    {
        var rig = await Rig.Start();
        var card = await rig.AddCard(BoardCardsHarness.Bugs, "To Do", "Fix crash", "ENG-13");
        await RenameColumns(rig, ("To Do", "Ready"));
        Assert.True((await rig.Bindings.Save(new SaveBoardBindingRequest(BoardCardsHarness.Bugs.Value, "Ready", BoardBindingRules.EventEnter, "bug-to-pr"), Token)).IsSuccess);
        await rig.CatchUp();
        var held = (await rig.Harness.Detail(card.Id)).Card;

        var runs = await rig.Dispatcher.DispatchTransition(new BoardBindingTransition(held.Id, held.Version, BoardBindingRules.EventEnter, FromColumn: null, ToColumn: held.Column), Token);

        Assert.True(runs.IsSuccess, runs.IsError ? runs.Error.Message : null);
        _ = Assert.Single(runs.Value);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_column_a_workflow_moves_cards_to_is_not_removed_and_the_refusal_names_the_workflow()
    {
        var (rig, _, _) = await AutoMoveRig();

        var dropped = await SetColumns(rig, static c => string.Equals(c, "In Review", StringComparison.Ordinal) ? null : c);
        var unused = await SetColumns(rig, static c => string.Equals(c, "Backlog", StringComparison.Ordinal) ? null : c);

        Assert.Equal(SindriErrors.InvalidInput.Code, dropped.Error.Code);
        Assert.Contains("'bug-to-pr'", dropped.Error.Message, StringComparison.Ordinal);
        Assert.True(unused.IsSuccess);
    }

    private static async Task Succeed(Rig rig, WorkflowRunId run)
    {
        await End(rig, run, WorkflowRunStatus.Succeeded);
        Assert.True((await rig.Outcomes.Settle(run, Token)).IsSuccess);
        await rig.CatchUp();
    }

    private static async Task RenameColumns(Rig rig, params (string From, string To)[] changes)
    {
        var renames = changes.ToDictionary(static c => c.From, static c => c.To, StringComparer.Ordinal);
        Assert.True((await SetColumns(rig, c => renames.GetValueOrDefault(c, c), renames)).IsSuccess);
    }

    // a person's edit of the board's columns: each column's new name, or null to remove it
    private static async Task<Result<BoardSettingsResponse>> SetColumns(Rig rig, Func<string, string?> change, IReadOnlyDictionary<string, string>? renames = null)
    {
        var board = (await rig.Harness.Boards.Views.Views.Get<BoardRow>(ViewNames.Boards, BoardCardsHarness.Bugs.Value, Token)).Value!;
        string[] columns = [.. board.Columns.Select(change).OfType<string>()];
        Result<BoardSettingsResponse> written;
        using (rig.Harness.Boards.Human())
        {
            var layout = new SetBoardLayoutService(rig.Bindings, new PassThroughScrubber(), rig.Harness.Boards.Slice.Callers, rig.Clock);
            written = await layout.Handle(new SetBoardLayoutRequest(board.Id.Value, Columns: columns, Renames: renames), Token);
        }

        await rig.CatchUp();
        return written;
    }
}
