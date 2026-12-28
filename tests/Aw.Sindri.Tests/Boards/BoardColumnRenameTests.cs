using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Views;
using Aw.Sindri.Features.Boards;
using Aw.Sindri.Testing;
using Aw.Sindri.Tests.Views;

namespace Aw.Sindri.Tests.Boards;

/// <summary>A column can be renamed (issue 6105): its cards and its rules go with it.</summary>
[System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
public sealed class BoardColumnRenameTests
{
    private static readonly BoardCardId _card = BoardCardId.From("crd-1");
    private static readonly BoardBindingId _rule = BoardBindingId.From("bnd-1");

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact, Trait("Lane", "unit")]
    public async Task The_column_keeps_its_place_its_cards_and_its_rules()
    {
        var h = await Start();

        var renamed = await Rename(h, "to do", "Next");

        Assert.Equal(["Backlog", "Next", "In Progress", "Drafts", "In Review", "Done"], renamed.Value.Board.Columns);
        Assert.Equal(renamed.Value.Board.Columns, (await Board(h)).Columns);
        Assert.Equal("Next", Assert.Single(await h.AllCards()).Column);
        var rule = await Rule(h);
        Assert.Equal(("Next", "Next", 1), (rule.Column, rule.OutcomeDestination, rule.Revision));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_rebuild_keeps_the_new_name()
    {
        var h = await Start();
        _ = await Rename(h, "To Do", "Next");

        await h.Rebuild();

        Assert.Equal("Next", Assert.Single(await h.AllCards()).Column);
        Assert.Equal("Next", (await Rule(h)).Column);
        Assert.Contains("Next", (await Board(h)).Columns);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("Nowhere", "Next")]
    [InlineData("To Do", "done")]
    [InlineData("To Do", "")]
    [InlineData("To Do", "two\nlines")]
    [InlineData("To Do", "To Do")]
    public async Task A_rename_that_cannot_be_done_writes_nothing(string from, string to)
    {
        var h = await Start();

        var renamed = await Rename(h, from, to);

        Assert.Equal(SindriErrors.InvalidInput.Code, renamed.Error.Code);
        Assert.Equal(0, h.Count(EventTypes.BoardLayoutUpdated));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_second_writer_that_read_the_old_columns_is_refused()
    {
        var h = await Start();

        var first = await Write(h, new BoardColumnRename("Backlog", "Later"), catchUp: false);
        var second = await Write(h, new BoardColumnRename("To Do", "Later"), catchUp: false);
        await h.Boards.CatchUp();

        Assert.False(first.IsError);
        Assert.Equal(SindriErrors.InvalidInput.Code, second.Error.Code);
        Assert.Equal(["Later", "To Do"], (await Board(h)).Columns.Take(2), StringComparer.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_column_can_be_renamed_back()
    {
        var h = await Start();

        _ = await Rename(h, "To Do", "Next");
        _ = await Rename(h, "Next", "To Do");

        Assert.Equal(DefaultBoard.Columns, (await Board(h)).Columns);
        Assert.Equal("To Do", Assert.Single(await h.AllCards()).Column);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_rule_saved_again_on_the_renamed_column_replaces_the_one_that_moved()
    {
        var h = await BoardCardsHarness.Start();
        var first = await SaveSkill(h, "To Do", "review");
        _ = await Rename(h, "To Do", "Next");

        var again = await SaveSkill(h, "Next", "fix-bug");

        Assert.Equal(first, again);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_rule_on_a_column_that_took_the_old_name_leaves_the_moved_rule_alone()
    {
        var h = await BoardCardsHarness.Start();
        var moved = await SaveSkill(h, "To Do", "review");
        _ = await Rename(h, "To Do", "Next");
        _ = await Rename(h, "Backlog", "To Do");

        var added = await SaveSkill(h, "To Do", "fix-bug");

        Assert.NotEqual(moved, added);
        var kept = (await h.Boards.Views.Views.Get<BoardBindingRow>(ViewNames.BoardBindings, moved.Value, Token)).Value!;
        Assert.Equal(("Next", "review"), (kept.Column, Assert.Single(kept.Skills!).Skill));
    }

    private static async Task<BoardBindingId> SaveSkill(BoardCardsHarness h, string column, string skill)
    {
        var bindings = new BoardBindings(h.Boards.Views.Views, h.Boards.Slice.Store, h.Boards.Slice.Held, h.Boards.Slice.Events, h.Progress(), workflows: null!, h.Boards.Slice.Clock);
        var request = new SaveBoardBindingRequest(BoardCardsHarness.Work.Value, column, BoardBindingRules.EventEnter, Workflow: null, Skills: [new BoardColumnSkill(skill)]);
        var saved = await bindings.Save(request, Token);
        await h.Boards.CatchUp();
        return saved.Value.Binding.Id;
    }

    private static async Task<BoardCardsHarness> Start()
    {
        var h = await BoardCardsHarness.Start();
        await h.Record(EventTypes.BoardCardAdded, new BoardCardAdded(_card, BoardCardsHarness.Work, "To Do", "Ship it", IssueKey: null, PrimaryPr: null), "board.card.added:crd-1");
        await h.Record(
            EventTypes.BoardBindingSaved,
            new BoardBindingSaved(_rule, BoardCardsHarness.Work, "To Do", BoardBindingRules.EventAction, "go", Filter: null, Workflow: null, WorkflowRevision: 0, SpecHash: null, Repo: null, InputMap: null, OutcomeDestination: "To Do", Revision: 1),
            "board.binding.saved:bnd-1:r1");
        return h;
    }

    private static Task<Result<BoardSettingsResponse>> Rename(BoardCardsHarness h, string from, string to) => Write(h, new BoardColumnRename(from, to), catchUp: true);

    private static async Task<Result<BoardSettingsResponse>> Write(BoardCardsHarness h, BoardColumnRename rename, bool catchUp)
    {
        var bindings = new BoardBindings(h.Boards.Views.Views, h.Boards.Slice.Store, h.Boards.Slice.Held, h.Boards.Slice.Events, h.Progress(), workflows: null!, h.Boards.Slice.Clock);
        Result<BoardSettingsResponse> renamed;
        using (h.Boards.Human())
        {
            var layout = new SetBoardLayoutService(bindings, new PassThroughScrubber(), h.Boards.Slice.Callers, h.Boards.Slice.Clock);
            renamed = await layout.Handle(new SetBoardLayoutRequest(BoardCardsHarness.Work.Value) { Column = rename }, Token);
        }

        if (catchUp)
        {
            await h.Boards.CatchUp();
        }

        return renamed;
    }

    private static async Task<BoardRow> Board(BoardCardsHarness h) =>
        (await h.Boards.Views.Views.Get<BoardRow>(ViewNames.Boards, BoardCardsHarness.Work.Value, Token)).Value!;

    private static async Task<BoardBindingRow> Rule(BoardCardsHarness h) =>
        (await h.Boards.Views.Views.Get<BoardBindingRow>(ViewNames.BoardBindings, _rule.Value, Token)).Value!;
}
