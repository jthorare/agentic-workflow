using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Features.Boards;

namespace Aw.Sindri.Tests.Boards;

/// <summary>
/// The default boards (issue 5044): the first read of the boards records one 'board.created' per profile repo, under an id that comes from the repo's 'owner/name' alone, so a second
/// read, two reads at once and a restart record none; a repo a board already reads gets none; and the new board shows the repo's open PRs on the read that made it.
/// </summary>
public sealed class DefaultBoardsTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static async Task<IReadOnlyList<BoardRow>> List(BoardsHarness h) => (await h.Reads().Handle(new GetBoardsRequest(), Token)).Value.Boards;

    [Fact, Trait("Lane", "unit")]
    public async Task The_first_read_makes_one_board_per_profile_repo_with_the_default_columns()
    {
        var h = await BoardsHarness.Start();

        var boards = await List(h);

        Assert.Equal([BoardsHarness.AwBoard, BoardsHarness.WebBoard], boards.Select(static b => b.Id.Value).Order(StringComparer.Ordinal), StringComparer.Ordinal);
        var recorded = h.Slice.Store.Events;
        Assert.Equal(["board.created:" + BoardsHarness.AwBoard, "board.created:" + BoardsHarness.WebBoard], recorded.Select(static e => e.IdempotencyKey), StringComparer.Ordinal);
        var aw = h.Created()[0];
        Assert.Equal((BoardsHarness.AwBoard, "Agentic-Workflow", "JThorare/Agentic-Workflow"), (aw.Board.Value, aw.Name, aw.Repo));
        Assert.Equal(["Backlog", "To Do", "In Progress", "Drafts", "In Review", "Done"], aw.Columns);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_second_read_makes_none_before_and_after_the_views_hold_the_boards()
    {
        var h = await BoardsHarness.Start();
        _ = await List(h);

        var lagging = await List(h);   // the views don't hold the two boards yet
        await h.CatchUp();
        var caughtUp = await List(h);

        Assert.Equal(2, h.Slice.Store.Events.Count);
        Assert.Equal(2, lagging.Count);
        Assert.Equal([BoardsHarness.AwBoard, BoardsHarness.WebBoard], caughtUp.Select(static b => b.Id.Value).Order(StringComparer.Ordinal), StringComparer.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Two_reads_at_once_make_one_board_per_repo()
    {
        var h = await BoardsHarness.Start();

        var reads = await Task.WhenAll(Task.Run(() => List(h), Token), Task.Run(() => List(h), Token));

        Assert.Equal(2, h.Created().Count);
        Assert.All(reads, static boards => Assert.Equal(2, boards.Count));
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_restart_makes_no_second_board(bool viewsCaughtUp)
    {
        var h = await BoardsHarness.Start();
        _ = await List(h);
        if (viewsCaughtUp)
        {
            await h.CatchUp();
        }

        h.Restart();
        var boards = await List(h);

        Assert.Equal(2, h.Slice.Store.Events.Count);
        Assert.Equal(2, boards.Count);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_repo_a_board_already_reads_gets_no_default_board()
    {
        var h = await BoardsHarness.Start();
        await h.Views.Fold(EventTypes.BoardCreated, new BoardCreated(BoardId.From("brd-1"), "Mine", ["Todo", "Done"], Repo: "jthorare/agentic-workflow"));   // the origin says JThorare/Agentic-Workflow

        var boards = await List(h);

        Assert.Equal(["brd-1", BoardsHarness.WebBoard], boards.Select(static b => b.Id.Value).Order(StringComparer.Ordinal), StringComparer.Ordinal);
        Assert.Equal(BoardsHarness.WebBoard, Assert.Single(h.Created()).Board.Value);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Two_checkouts_of_one_repo_share_one_board()
    {
        var h = await BoardsHarness.Start(lease: true, new RepoEntry("aw", BoardsHarness.Aw), new RepoEntry("aw-2", "/work/second"));
        _ = h.Tree.Checkout("/work/second", "https://github.com/jthorare/agentic-workflow");

        var boards = await List(h);

        Assert.Equal(BoardsHarness.AwBoard, Assert.Single(boards).Id.Value);
        _ = Assert.Single(h.Slice.Store.Events);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Without_the_lease_or_with_stalled_views_nothing_is_made()
    {
        var down = await BoardsHarness.Start(lease: false);
        var stalled = await BoardsHarness.Start();
        stalled.Views.Publish(stalledAt: 1);

        Assert.Empty(await List(down));
        Assert.Empty(await List(stalled));
        Assert.Empty(down.Slice.Store.Events);
        Assert.Empty(stalled.Slice.Store.Events);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_checkout_with_no_origin_gets_no_board_and_git_is_asked_again_only_after_30_seconds()
    {
        var h = await BoardsHarness.Start(lease: true, new RepoEntry("local", "/work/local"));
        _ = h.Tree.Checkout("/work/local");

        Assert.Empty(await List(h));
        Assert.Empty(await List(h));
        Assert.Equal(1, h.Tree.OriginReads);

        _ = h.Tree.Checkout("/work/local", "git@github.com:jthorare/local.git");
        h.Slice.Clock.Advance(TimeSpan.FromSeconds(31));

        Assert.Equal("repo:jthorare:local", Assert.Single(await List(h)).Id.Value);
        Assert.Equal(2, h.Tree.OriginReads);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_checkout_with_an_origin_is_read_from_git_once()
    {
        var h = await BoardsHarness.Start();
        _ = await List(h);
        await h.CatchUp();

        _ = await List(h);
        _ = await List(h);

        Assert.Equal(2, h.Tree.OriginReads);   // one per checkout
    }

    [Fact, Trait("Lane", "unit")]
    public async Task The_read_that_makes_a_default_board_shows_its_repos_open_prs_on_it()
    {
        var h = await BoardsHarness.Start();
        h.Open(BoardPulls.Open(7), BoardPulls.Open(8) with { Draft = true }, BoardPulls.Open(9) with { Repo = "jthorare/web" });

        var read = await h.Reads().Handle(new GetBoardsRequest(BoardsHarness.AwBoard), Token);

        Assert.True(read.IsSuccess, read.IsError ? read.Error.ToString() : null);
        var composed = read.Value.Board;
        Assert.NotNull(composed);
        Assert.Equal(BoardsHarness.AwBoard, composed.Board.Id.Value);
        List<(string, string)> expected = [(BoardPulls.Repo + "#7", BoardPrOnlyCard.InReview), (BoardPulls.Repo + "#8", BoardPrOnlyCard.Drafts)];
        Assert.Equal(expected, composed.PrOnly.Select(static o => (o.Pr.Pr, o.Column)).Order());
        Assert.All(composed.PrOnly, o => Assert.Contains(o.Column, composed.Board.Columns, StringComparer.Ordinal));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task After_the_views_catch_up_the_default_board_still_composes_the_radar()
    {
        var h = await BoardsHarness.Start();
        h.Open(BoardPulls.Open(7));
        _ = await List(h);
        await h.CatchUp();

        var read = await h.Reads().Handle(new GetBoardsRequest(BoardsHarness.AwBoard), Token);

        Assert.Equal(BoardPulls.Repo + "#7", Assert.Single(read.Value.Board!.PrOnly).Pr.Pr);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("JThorare/Agentic-Workflow", "repo:jthorare:agentic-workflow")]
    [InlineData("acme/web.app_2", "repo:acme:web.app_2")]
    public void The_default_board_id_is_the_repo_in_lower_case(string repo, string id) => Assert.Equal(id, DefaultBoard.IdOf(repo).Value);

    [Fact, Trait("Lane", "unit")]
    public void A_repo_name_that_is_no_board_id_gets_a_hashed_id_that_ignores_case()
    {
        var id = DefaultBoard.IdOf("acme/a..b").Value;

        Assert.Matches("^repo:[0-9a-f]{32}$", id);
        Assert.Equal(id, DefaultBoard.IdOf("Acme/A..B").Value);
        Assert.NotEqual(id, DefaultBoard.IdOf("acme/a..c").Value, StringComparer.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public void A_default_boards_name_is_no_longer_than_a_typed_one()
    {
        var made = DefaultBoard.For("acme/" + new string('r', 100));

        Assert.Equal(DefaultBoard.MaxName, made.Name.Length);
    }

    [Fact, Trait("Lane", "unit")]
    public void A_cut_name_never_ends_in_half_a_character()
    {
        var cut = DefaultBoard.Cut(new string('a', 79) + "\U0001F600tail");

        Assert.Equal(new string('a', 79) + "…", cut);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("  Sprint 12 ", "Sprint 12")]
    [InlineData("", null)]
    [InlineData("   ", null)]
    [InlineData("two\nlines", null)]
    [InlineData(null, null)]
    public void A_board_name_is_one_line_of_1_to_80_characters(string? typed, string? name)
    {
        Assert.Equal(name, DefaultBoard.Name(typed));
        Assert.Null(DefaultBoard.Name(new string('x', DefaultBoard.MaxName + 1)));
        Assert.NotNull(DefaultBoard.Name(new string('x', DefaultBoard.MaxName)));
    }
}
