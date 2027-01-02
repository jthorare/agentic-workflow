using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Features.Boards;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.Boards;

/// <summary>The board's add box takes an issue key or link (issue 5952): the card stands for that issue, with its title and key; a plain title stays one.</summary>
[Lane(TestLane.Unit)]
public sealed partial class PastedIssueCardTests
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

    private static UpsertBoardCardService Service(BoardCardsHarness h, string? closed = null, IGitHubIssueTitleReader? github = null)
    {
        var gate = h.Gate();
        var cards = h.Cards(gate);
        var pasted = new PastedIssue(h.Boards.Views.Views, new ClosedIssue(closed), new Linear(), github ?? new GitHub());
        return new(cards, h.Boards.Slice.Callers, new PastedIssueCard(pasted, cards, gate));
    }

    private static async Task Remove(BoardCardsHarness h, BoardCardId card)
    {
        var removed = await h.Cards().SetRemoved(new BoardCardArchiving(card, Archived: true, Version: null, Hold: null), Token);
        Assert.True(removed.IsSuccess, removed.IsError ? removed.Error.ToString() : null);
        await h.Boards.CatchUp();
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

    private static async Task Archive(BoardCardsHarness h, BoardCardId card)
    {
        var archived = await h.Cards().Move(new BoardCardMoving(card, "Done", Automated: true) { Archive = true }, Token);
        Assert.True(archived.IsSuccess, archived.IsError ? archived.Error.ToString() : null);
        await h.Boards.CatchUp();
    }

    [Theory]
    [InlineData("In Review", null, "In Review", false)]
    [InlineData(null, null, "Done", false)]
    [InlineData("In Review", "AW-12", "In Review", true)]
    public async Task Pasting_the_issue_of_a_card_cleanup_archived_brings_it_back_and_holds_it_when_the_issue_is_closed(string? column, string? closed, string shown, bool handsOff)
    {
        var h = await Start();
        using var human = h.Boards.Human();
        var card = await Add(h, "AW-12");
        await Archive(h, card.Id);

        var added = await Service(h, closed).Handle(new UpsertBoardCardRequest(_repoBoard.Value, "AW-12") { TitleMayNameIssue = true, Column = column }, Token);

        Assert.True(added.IsSuccess, added.IsError ? added.Error.ToString() : null);
        var stored = (await h.Detail(card.Id)).Card;
        Assert.Equal((card.Id, true, false, false, shown, handsOff), (added.Value.Card.Id, added.Value.Changed, stored.Removed, stored.Archived, stored.Column, stored.HandsOff));
    }

    [Fact]
    public async Task A_restore_into_the_column_the_card_already_has_still_answers_that_it_changed()
    {
        var h = await Start();
        using var human = h.Boards.Human();
        var card = await Add(h, "AW-12");
        await Remove(h, card.Id);

        var added = await Service(h).Handle(new UpsertBoardCardRequest(_repoBoard.Value, "AW-12") { TitleMayNameIssue = true, Column = card.Column }, Token);

        Assert.True(added.Value.Changed);
        Assert.True(added.Value.Accepted.Sequence > 0);
    }

    [Fact]
    public async Task A_live_card_of_the_issue_wins_over_a_removed_one_and_a_removed_one_over_an_archived_one()
    {
        var h = await Start();
        using var human = h.Boards.Human();
        var archived = await Keyed(h, "one");
        var removed = await Keyed(h, "two");
        var live = await Keyed(h, "three");
        await Archive(h, archived);
        await Remove(h, removed);

        var first = await Add(h, "AW-12");
        await Archive(h, live);
        var second = await Add(h, "AW-12");

        Assert.Equal((live, removed), (first.Id, second.Id));
    }

    // a card another writer made for the same issue, under its own source
    private static async Task<BoardCardId> Keyed(BoardCardsHarness h, string source)
    {
        var made = await h.Cards().Upsert(new BoardCardUpsert(_repoBoard, BoardCardIds.Local(source), "Card " + source, "AW-12"), Token);
        Assert.True(made.IsSuccess, made.IsError ? made.Error.ToString() : null);
        await h.Boards.CatchUp();
        return made.Value.Card.Id;
    }

    [Theory]
    [InlineData("#34", "GH-34", true)]
    [InlineData("AW-12", "AW-12", true)]
    [InlineData("#34", "GH-35", false)]
    public async Task A_new_card_of_a_closed_issue_is_held_so_the_closed_issue_cleanup_leaves_it(string typed, string closed, bool held)
    {
        var h = await Start();
        using var human = h.Boards.Human();

        var added = await Service(h, closed).Handle(new UpsertBoardCardRequest(_repoBoard.Value, typed) { TitleMayNameIssue = true }, Token);

        Assert.True(added.IsSuccess, added.IsError ? added.Error.ToString() : null);
        var stored = await h.Detail(added.Value.Card.Id);
        Assert.Equal((held, held, false), (added.Value.Card.HandsOff, stored.Card.HandsOff, stored.Card.Archived));
        Assert.Equal(held, stored.History[^1].Reason?.Contains("the issue is closed", StringComparison.Ordinal) ?? false);
    }

    private static async Task<BoardCardRow> Add(BoardCardsHarness h, string typed, BoardId? board = null)
    {
        var added = await Service(h).Handle(new UpsertBoardCardRequest((board ?? _repoBoard).Value, typed) { TitleMayNameIssue = true }, Token);
        Assert.True(added.IsSuccess, added.IsError ? added.Error.ToString() : null);
        await h.Boards.CatchUp();   // why: the command chain waits for the views before the next paste is read
        return added.Value.Card;
    }

    [Theory]
    [InlineData("AW-12")]
    [InlineData("  AW-12 ")]
    [InlineData("https://linear.app/acme/issue/AW-12/fix-the-login")]
    [InlineData("https://linear.app/acme/issue/aw-12")]
    [InlineData("https://linear.app/acme/issue/AW-12/fix-the-login#comment-1a2b")]
    [InlineData("https://linear.app/acme/issue/AW-12#comment-1a2b")]
    [InlineData("https://linear.app/acme/issue/AW-12?tab=activity")]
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
    [InlineData("https://github.com/acme/app/issues/34#issuecomment-345")]
    [InlineData("https://github.com/acme/app/issues/34/?notification=1#issuecomment-345")]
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
    [InlineData("https://linear.app/acme/issue/ZZ-9/gone", "https://linear.app/acme/issue/ZZ-9/gone", "ZZ-9")]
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
    [InlineData("https://github.com/acme/lib/issues/34")]
    [InlineData("https://github.com/acme/lib/issues/34#issuecomment-345")]
    [InlineData("https://github.com/acme/app/issues/34abc")]
    [InlineData("https://github.com/acme/app/issues/34/events")]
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

    [Fact]
    public async Task On_a_board_with_no_repository_the_same_number_of_two_repositories_is_two_plain_cards_and_a_bare_key_is_neither()
    {
        var h = await Start();
        const string App = "https://github.com/acme/app/issues/34";
        const string Lib = "https://github.com/acme/lib/issues/34";
        List<BoardCardRow> cards = [];
        foreach (var typed in (string[])[App, Lib, "GH-34"])
        {
            using var human = h.Boards.Slice.Callers.Enter(A.Caller().Human().Build() with { CommandId = CommandId.From(new Guid(cards.Count + 1, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0)) });   // why: each add is its own command
            cards.Add(await Add(h, typed, BoardCardsHarness.Work));
        }

        Assert.Equal([App, Lib, "GH-34"], cards.Select(static c => c.Title), StringComparer.Ordinal);
        Assert.Equal(3, cards.Select(static c => c.Id).Distinct().Count());
    }

    [Fact]
    public async Task A_card_a_sync_adds_while_the_title_is_looked_up_is_the_one_the_paste_lands_on()
    {
        var h = await Start();
        using var human = h.Boards.Human();
        List<BoardCardRow> synced = [];
        var github = new GitHub(async () =>
        {
            synced.Add((await h.Cards().Upsert(new BoardCardUpsert(_repoBoard, BoardCardIds.Local("sync"), "Synced title", "GH-34"), Token)).Value.Card);
            await h.Boards.CatchUp();
        });

        var added = await Service(h, github: github).Handle(new UpsertBoardCardRequest(_repoBoard.Value, "#34") { TitleMayNameIssue = true }, Token);

        Assert.Equal((synced[0].Id, "Synced title", false), (added.Value.Card.Id, added.Value.Card.Title, added.Value.Changed));
        _ = Assert.Single(await h.AllCards(), static c => c.Board == _repoBoard);
    }

    private sealed class Linear : IIssueTitleLookup
    {
        public ValueTask<IssueTitleMatch?> Find(string issueKey, CancellationToken cancellationToken) =>
            ValueTask.FromResult(string.Equals(issueKey, "AW-12", StringComparison.Ordinal) ? new IssueTitleMatch("Fix the login timeout", _linearSource) : null);
    }

    private sealed class ClosedIssue(string? key) : IClosedIssueIndex
    {
        public ValueTask<Result<IReadOnlySet<string>>> Closed(IReadOnlyList<BoardIssueRef> issues, CancellationToken cancellationToken) =>
            ValueTask.FromResult(Results.Success<IReadOnlySet<string>>(issues.Select(static i => i.Key).Where(k => string.Equals(k, key, StringComparison.Ordinal)).ToHashSet(StringComparer.OrdinalIgnoreCase)));
    }

    private sealed class GitHub(Func<Task>? during = null) : IGitHubIssueTitleReader
    {
        public async ValueTask<string?> Title(BoardIssueRef issue, CancellationToken cancellationToken)
        {
            if (during is not null)
            {
                await during();
            }

            return string.Equals(issue.Key, "GH-34", StringComparison.Ordinal) && string.Equals(issue.Repo, "acme/app", StringComparison.Ordinal) ? "Crash on start" : null;
        }
    }
}
