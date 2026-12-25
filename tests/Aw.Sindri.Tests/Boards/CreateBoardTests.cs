using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Text;
using Aw.Sindri.Features.Boards;
using Aw.Sindri.Host.Catalog;

namespace Aw.Sindri.Tests.Boards;

/// <summary>
/// 'sindri board create' (issue 5044): one 'board.created' under a new 'brd_' id with the default columns; a typed repo is a profile repo by its profile name or its origin's
/// owner/name; an unknown repo and a bad name are SND-API-INVALID; a name another board of the same repo has is SND-BOARD-409; an agent session may run it.
/// </summary>
public sealed class CreateBoardTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact, Trait("Lane", "unit")]
    public async Task A_board_is_recorded_with_its_name_the_default_columns_and_the_repo()
    {
        var h = await BoardsHarness.Start();
        using var human = h.Human();

        var made = await h.Create().Handle(new CreateBoardRequest("  Sprint 12 ", "jthorare/agentic-workflow"), Token);

        Assert.True(made.IsSuccess, made.IsError ? made.Error.ToString() : null);
        var recorded = Assert.Single(h.Slice.Store.Events);
        var payload = Assert.Single(h.Created());
        Assert.Equal((EventTypes.BoardCreated, "board.created:" + payload.Board.Value), (recorded.Envelope.Type, recorded.IdempotencyKey));
        Assert.StartsWith("brd_", payload.Board.Value, StringComparison.Ordinal);
        Assert.Equal(("Sprint 12", "JThorare/Agentic-Workflow"), (payload.Name, payload.Repo));   // the repo as the origin spells it
        Assert.Equal(["Backlog", "To Do", "In Progress", "Drafts", "In Review", "Done"], payload.Columns);
        Assert.Equal((recorded.Sequence, payload.Board, "Sprint 12", payload.Repo), (made.Value.Accepted.Sequence, made.Value.Board.Id, made.Value.Board.Name, made.Value.Board.Repo));
        Assert.Equal(payload.Columns, made.Value.Board.Columns);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_repo_is_also_named_by_its_profile_name_and_no_repo_reads_every_repo()
    {
        var h = await BoardsHarness.Start();
        using var human = h.Human();

        var named = await h.Create().Handle(new CreateBoardRequest("Web work", "WEB"), Token);
        var every = await h.Create().Handle(new CreateBoardRequest("Everything"), Token);

        Assert.Equal("jthorare/web", named.Value.Board.Repo);
        Assert.True(every.IsSuccess, every.IsError ? every.Error.ToString() : null);
        Assert.Null(every.Value.Board.Repo);
        Assert.NotEqual(named.Value.Board.Id, every.Value.Board.Id);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task An_unknown_repo_and_a_profile_repo_with_no_origin_are_invalid_input_and_record_nothing()
    {
        var h = await BoardsHarness.Start(lease: true, new RepoEntry("web", BoardsHarness.Web), new RepoEntry("local", "/work/local"));
        _ = h.Tree.Checkout("/work/local");
        using var human = h.Human();

        var unknown = await h.Create().Handle(new CreateBoardRequest("Board", "acme/nope"), Token);
        var noOrigin = await h.Create().Handle(new CreateBoardRequest("Board", "local"), Token);

        Assert.Equal(SindriErrors.InvalidInput.Code, unknown.Error.Code);
        Assert.Contains("'acme/nope' is not a repo of the profile", unknown.Error.Message, StringComparison.Ordinal);
        Assert.Equal(SindriErrors.InvalidInput.Code, noOrigin.Error.Code);
        Assert.Contains("'local' has no origin", noOrigin.Error.Message, StringComparison.Ordinal);
        Assert.Empty(h.Slice.Store.Events);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_name_another_board_of_the_same_repo_has_is_a_conflict_and_another_repo_may_reuse_it()
    {
        var h = await BoardsHarness.Start();
        using var human = h.Human();
        _ = await h.Create().Handle(new CreateBoardRequest("Sprint", "web"), Token);
        _ = await h.Create().Handle(new CreateBoardRequest("Sprint"), Token);
        await h.CatchUp();

        var again = await h.Create().Handle(new CreateBoardRequest(" sprint ", "jthorare/web"), Token);
        var everyAgain = await h.Create().Handle(new CreateBoardRequest("SPRINT"), Token);
        var other = await h.Create().Handle(new CreateBoardRequest("Sprint", "agentic-workflow"), Token);

        Assert.Equal((SindriErrors.BoardNameTaken.Code, "SND-BOARD-409"), (again.Error.Code, SindriErrors.BoardNameTaken.Code));
        Assert.Equal(SindriErrors.BoardNameTaken.Code, everyAgain.Error.Code);
        Assert.True(other.IsSuccess, other.IsError ? other.Error.ToString() : null);
        Assert.Equal(3, h.Slice.Store.Events.Count);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task The_default_board_of_a_repo_holds_its_name_too()
    {
        var h = await BoardsHarness.Start();
        _ = await h.Reads().Handle(new GetBoardsRequest(), Token);   // makes 'web' for jthorare/web
        await h.CatchUp();
        using var human = h.Human();

        var taken = await h.Create().Handle(new CreateBoardRequest("Web", "web"), Token);

        Assert.Equal(SindriErrors.BoardNameTaken.Code, taken.Error.Code);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("two\nlines")]
    [InlineData("xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx")]
    public async Task A_bad_name_is_invalid_input(string name)
    {
        var h = await BoardsHarness.Start();
        using var human = h.Human();

        var made = await h.Create().Handle(new CreateBoardRequest(name), Token);

        Assert.Equal(SindriErrors.InvalidInput.Code, made.Error.Code);
        Assert.Empty(h.Slice.Store.Events);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task An_agent_session_may_make_a_board_and_no_caller_is_refused()
    {
        var h = await BoardsHarness.Start();

        var nobody = await h.Create().Handle(new CreateBoardRequest("Board"), Token);
        using var session = h.Session();
        var made = await h.Create().Handle(new CreateBoardRequest("Board"), Token);

        Assert.Equal(SindriErrors.AuthRefused.Code, nobody.Error.Code);
        Assert.True(made.IsSuccess, made.IsError ? made.Error.ToString() : null);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Without_the_lease_it_is_not_running()
    {
        var h = await BoardsHarness.Start(lease: false);
        using var human = h.Human();

        var made = await h.Create().Handle(new CreateBoardRequest("Board"), Token);

        Assert.Equal(SindriErrors.NotRunning.Code, made.Error.Code);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_name_made_a_moment_ago_is_taken_before_the_views_hold_it()
    {
        var h = await BoardsHarness.Start();
        using var human = h.Human();
        _ = await h.Create().Handle(new CreateBoardRequest("Sprint", "web"), Token);

        var again = await h.Create().Handle(new CreateBoardRequest("sprint", "web"), Token);

        Assert.Equal(SindriErrors.BoardNameTaken.Code, again.Error.Code);
        _ = Assert.Single(h.Created());
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_board_made_a_moment_ago_is_listed_and_its_repo_gets_no_default_board()
    {
        var h = await BoardsHarness.Start();
        using var human = h.Human();
        var made = await h.Create().Handle(new CreateBoardRequest("Web work", "web"), Token);

        var listed = (await h.Reads().Handle(new GetBoardsRequest(), Token)).Value.Boards;

        Assert.Equal(made.Value.Board.Id, Assert.Single(listed, static b => string.Equals(b.Repo, "jthorare/web", StringComparison.Ordinal)).Id);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_name_that_scrubbing_makes_longer_is_cut_to_the_longest_name()
    {
        var h = await BoardsHarness.Start();
        using var human = h.Human();

        var made = await h.Create(new LengtheningScrubber()).Handle(new CreateBoardRequest(new string('a', 70)), Token);

        Assert.True(made.IsSuccess, made.IsError ? made.Error.ToString() : null);
        Assert.Equal(DefaultBoard.MaxName, made.Value.Board.Name.Length);
    }

    [Fact, Trait("Lane", "unit")]
    public void The_catalog_row_is_a_desk_post_a_session_may_run_and_it_waits_for_the_views()
    {
        var row = Assert.Single(BoardRows.All, static r => r.Action == ActionId.From("CreateBoard"));

        Assert.Equal(
            (ActionId.From("CreateBoard"), typeof(CreateBoardRequest), ActionClass.Desk, "POST", "/sindri/boards", "sindri board create <name> [--repo <repo>] [--project <key>] [--assigned-to-me]", "ready"),
            (row.Action, row.CommandType, row.Class, row.Method, row.Route, row.Cli.Text, row.Ui));
        Assert.True(row is { SessionOk: true, ReadsViews: true, Destructive: false, NeedsTerminal: false });
    }

    // a scrubber whose redaction marks are longer than what they replace
    private sealed class LengtheningScrubber : ITextScrubber
    {
        public string Scrub(string text) => text + new string('*', 20);
    }
}
