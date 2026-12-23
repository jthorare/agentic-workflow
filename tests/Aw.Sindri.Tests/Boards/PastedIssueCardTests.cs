using Aw.Kernel.Testing;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Features.Boards;
using Aw.Sindri.Testing.Boards;

namespace Aw.Sindri.Tests.Boards;

/// <summary>The board's add box takes an issue key or link (issue 5952): the card stands for that issue, with its title and key; a plain title stays one.</summary>
[Lane(TestLane.Unit)]
public sealed class PastedIssueCardTests
{
    private static readonly BoardId _repoBoard = BoardId.From("brd-repo");
    private static readonly BoardCardSource _linearSource = BoardCardIds.Linear(BoardCardsHarness.Issue)!;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static async Task<BoardCardsHarness> Start()
    {
        var h = await BoardCardsHarness.Start();
        await h.Record(EventTypes.BoardCreated, new BoardCreated(_repoBoard, "Repo", DefaultBoard.Columns, Repo: "acme/app"), "board.created:" + _repoBoard.Value);
        await h.Boards.CatchUp();
        return h;
    }

    private static UpsertBoardCardService Service(BoardCardsHarness h)
    {
        var gate = h.Gate();
        var cards = h.Cards(gate);
        var restore = new ArchiveBoardCardService(cards, gate, new FakeCardRuns(), h.Boards.Views.Views, new NoneClosed(), h.Boards.Slice.Callers);
        return new(cards, h.Boards.Slice.Callers, new PastedIssue(h.Boards.Views.Views, new Linear(), new GitHub()), new RemovedCardReturn(restore, cards, gate));
    }

    private static async Task Remove(BoardCardsHarness h, BoardCardId card)
    {
        var removed = await h.Cards().SetRemoved(new BoardCardArchiving(card, Archived: true, Version: null, Hold: null), Token);
        Assert.True(removed.IsSuccess, removed.IsError ? removed.Error.ToString() : null);
    }

    [Theory]
    [InlineData("AW-12", "AW-12")]
    [InlineData("#34", "https://github.com/acme/app/issues/34")]
    public async Task Pasting_the_issue_of_a_removed_card_brings_it_back_in_the_column_it_was_typed_in(string first, string again)
    {
        var h = await Start();
        using var human = h.Boards.Human();
        var card = await Add(h, first);
        await Remove(h, card.Id);

        var added = await Service(h).Handle(new UpsertBoardCardRequest(_repoBoard.Value, again) { TitleMayNameIssue = true, Column = "In Review" }, Token);

        Assert.True(added.IsSuccess, added.IsError ? added.Error.ToString() : null);
        var stored = (await h.Detail(card.Id)).Card;
        Assert.Equal((card.Id, false, false, "In Review"), (added.Value.Card.Id, stored.Removed, stored.Archived, stored.Column));
    }

    [Fact]
    public async Task A_sync_or_an_add_naming_the_work_leaves_a_removed_card_removed()
    {
        var h = await Start();
        using var human = h.Boards.Human();
        var card = await Add(h, "AW-12");
        await Remove(h, card.Id);

        var synced = await h.Cards().Upsert(new BoardCardUpsert(_repoBoard, _linearSource, "Fix the login timeout", "AW-12", Column: null, PrimaryPr: null) { Synced = true }, Token);
        var named = await Service(h).Handle(new UpsertBoardCardRequest(_repoBoard.Value, "Fix the login timeout") { LinearIssue = BoardCardsHarness.Issue, IssueKey = "AW-12" }, Token);

        Assert.True(synced.IsSuccess && named.IsSuccess);
        Assert.True((await h.Detail(card.Id)).Card.Removed);
    }

    private static async Task<BoardCardRow> Add(BoardCardsHarness h, string typed, BoardId? board = null)
    {
        var added = await Service(h).Handle(new UpsertBoardCardRequest((board ?? _repoBoard).Value, typed) { TitleMayNameIssue = true }, Token);
        Assert.True(added.IsSuccess, added.IsError ? added.Error.ToString() : null);
        return added.Value.Card;
    }

    [Theory]
    [InlineData("AW-12")]
    [InlineData("  AW-12 ")]
    [InlineData("https://linear.app/acme/issue/AW-12/fix-the-login")]
    [InlineData("https://linear.app/acme/issue/aw-12")]
    public async Task A_linear_key_or_link_makes_the_card_of_that_issue(string typed)
    {
        var h = await Start();
        using var human = h.Boards.Human();

        var card = await Add(h, typed);

        Assert.Equal(("Fix the login timeout", "AW-12", _linearSource.Identity), (card.Title, card.IssueKey, card.Source?.Identity));
    }

    [Theory]
    [InlineData("#34")]
    [InlineData("GH-34")]
    [InlineData("https://github.com/acme/app/issues/34")]
    public async Task A_github_number_or_link_makes_the_card_of_that_issue_and_twice_is_one_card(string typed)
    {
        var h = await Start();
        using var human = h.Boards.Human();

        var card = await Add(h, typed);
        var again = await Add(h, "https://github.com/acme/app/issues/34");

        Assert.Equal(("Crash on start", "GH-34"), (card.Title, card.IssueKey));
        Assert.Equal((card.Id, "Crash on start"), (again.Id, again.Title));
    }

    [Theory]
    [InlineData("ZZ-9", "ZZ-9", "ZZ-9")]
    [InlineData("https://linear.app/acme/issue/ZZ-9/gone", "ZZ-9", "ZZ-9")]
    [InlineData("#999", "#999", "GH-999")]
    public async Task An_issue_nothing_knows_the_title_of_is_still_tied_by_its_key(string typed, string title, string key)
    {
        var h = await Start();
        using var human = h.Boards.Human();

        var card = await Add(h, typed);

        Assert.Equal((title, key), (card.Title, card.IssueKey));
    }

    [Theory]
    [InlineData("Tidy the logs")]
    [InlineData("Look into AW-12 again")]
    [InlineData("aw-12")]
    [InlineData("https://example.com/issue/AW-12")]
    public async Task A_plain_title_stays_a_plain_title(string typed)
    {
        var h = await Start();
        using var human = h.Boards.Human();

        var card = await Add(h, typed);

        Assert.Null(card.IssueKey);
        Assert.Equal((typed, BoardCardSource.Local), (card.Title, card.Source?.Kind));
    }

    [Fact]
    public async Task A_number_on_a_board_with_no_repository_is_a_plain_title_as_before()
    {
        var h = await Start();
        using var human = h.Boards.Human();

        var card = await Add(h, "#34", BoardCardsHarness.Work);

        Assert.Equal(("#34", "GH-34"), (card.Title, card.IssueKey));   // the key the add already read from a leading number (#5809)
    }

    private sealed class Linear : IIssueTitleLookup
    {
        public ValueTask<IssueTitleMatch?> Find(string issueKey, CancellationToken cancellationToken) =>
            ValueTask.FromResult(string.Equals(issueKey, "AW-12", StringComparison.Ordinal) ? new IssueTitleMatch("Fix the login timeout", _linearSource) : null);
    }

    private sealed class NoneClosed : IClosedIssueIndex
    {
        public ValueTask<Result<IReadOnlySet<string>>> Closed(IReadOnlyList<BoardIssueRef> issues, CancellationToken cancellationToken) =>
            ValueTask.FromResult(Results.Success<IReadOnlySet<string>>(new HashSet<string>(StringComparer.OrdinalIgnoreCase)));
    }

    private sealed class GitHub : IGitHubIssueTitleReader
    {
        public ValueTask<string?> Title(BoardIssueRef issue, CancellationToken cancellationToken) =>
            ValueTask.FromResult(string.Equals(issue.Key, "GH-34", StringComparison.Ordinal) && string.Equals(issue.Repo, "acme/app", StringComparison.Ordinal) ? "Crash on start" : null);
    }
}
