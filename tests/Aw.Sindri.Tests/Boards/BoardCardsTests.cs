using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Tests.Sessions;

namespace Aw.Sindri.Tests.Boards;

/// <summary>
/// One card per piece of work (issue 5247): two deliveries, a restart with a projector rebuild and a PR replacement leave one card with its whole history; a Linear key change
/// keeps the card; an update never moves the column, the hands-off flag or a link; a link another card holds is a conflict on the asking card; a reverted fix reopens the same
/// card; two writers at once give one card.
/// </summary>
public sealed class BoardCardsTests
{
    private const string Pr1 = "jthorare/agentic-workflow#101";
    private const string Pr2 = "jthorare/agentic-workflow#102";
    private const string Revert = "jthorare/agentic-workflow#109";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static BoardCardUpsert Linear(BoardId board, string issue = BoardCardsHarness.Issue, string title = "Login times out", string? key = "AW-12") =>
        // why: the harness's issue ids are uuids
        new(board, BoardCardIds.Linear(issue, "acme")!, title, key);

    [Fact, Trait("Lane", "unit")]
    public async Task Two_deliveries_a_restart_and_a_pr_replacement_leave_one_card_with_its_whole_history()
    {
        var h = await BoardCardsHarness.Start();
        var first = (await h.Cards().Upsert(Linear(BoardCardsHarness.Work), Token)).Value;
        var second = (await h.Cards().Upsert(Linear(BoardCardsHarness.Work), Token)).Value;
        var card = first.Card.Id;
        _ = (await h.Cards().Link(new BoardCardLinking(card, BoardCardLinkKind.Pr, "JThorare/Agentic-Workflow#101", Primary: true, "run:r1"), Token)).Value;
        var again = (await h.Cards().Link(new BoardCardLinking(card, BoardCardLinkKind.Pr, Pr1, Primary: true, "run:r1"), Token)).Value;
        _ = (await h.Cards().Link(new BoardCardLinking(card, BoardCardLinkKind.Run, "r1"), Token)).Value;
        _ = (await h.Cards().Link(new BoardCardLinking(card, BoardCardLinkKind.Session, "claude-code.ab12"), Token)).Value;
        _ = (await h.Cards().Link(new BoardCardLinking(card, BoardCardLinkKind.Branch, "jthorare/agentic-workflow:fix/login"), Token)).Value;
        _ = (await h.Cards().Link(new BoardCardLinking(card, BoardCardLinkKind.Evidence, "https://example.test/proof/1"), Token)).Value;
        var replaced = (await h.Cards().Link(new BoardCardLinking(card, BoardCardLinkKind.Pr, Pr2, Primary: true, "run:r2"), Token)).Value;
        var before = BoardCardsHarness.Json(await h.Detail(card));

        await h.Rebuild();   // a restart: a new writer over views folded again from the ledger
        var after = await h.Detail(card);

        Assert.Equal((true, false, false), (first.Changed, second.Changed, again.Changed));
        Assert.Equal(card, second.Card.Id);
        Assert.Equal(card, Assert.Single(await h.AllCards()).Id);
        Assert.Equal((1, 6, 2), (h.Count(EventTypes.BoardCardAdded), h.Count(EventTypes.BoardCardLinked), h.Count(EventTypes.BoardCardPrBound)));
        Assert.Equal((Pr2, 3L), (replaced.Card.PrimaryPr, replaced.Card.Version));
        Assert.Equal(before, BoardCardsHarness.Json(after));
        Assert.Equal((Pr2, "Backlog", 3L), (after.Card.PrimaryPr, after.Card.Column, after.Card.Version));
        Assert.Equal(
            [("pr", Pr1, false), ("run", "r1", false), ("session", "claude-code.ab12", false), ("branch", "jthorare/agentic-workflow:fix/login", false), ("evidence", "https://example.test/proof/1", false), ("pr", Pr2, true)],
            after.Links.Select(static l => (l.Kind, l.Reference, l.Primary)));
        Assert.Equal("run:r1", after.Links[0].From);
        Assert.Equal(
            [BoardCardChange.Added, BoardCardChange.Primary, BoardCardChange.Linked, BoardCardChange.Linked, BoardCardChange.Linked, BoardCardChange.Linked, BoardCardChange.Linked, BoardCardChange.Primary, BoardCardChange.Linked],
            after.History.Select(static l => l.Change));
        Assert.Equal(("pr:" + Pr2, Pr1), (after.History[^2].Target, after.History[^2].Replaced));   // the PR it replaced stays named
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_linear_key_change_keeps_the_card_and_an_update_never_resets_column_hands_off_or_links()
    {
        var h = await BoardCardsHarness.Start();
        var card = (await h.Cards().Upsert(Linear(BoardCardsHarness.Work), Token)).Value.Card.Id;
        _ = (await h.Cards().Link(new BoardCardLinking(card, BoardCardLinkKind.Pr, Pr1, Primary: true), Token)).Value;
        await h.Record(EventTypes.BoardCardMoved, new BoardCardMoved(card, "In Review", Version: 3), "moved");
        await h.Record(EventTypes.BoardCardFlagsSet, new BoardCardFlagsSet(card, HandsOff: true, Version: 4), "flags");

        var moved = (await h.Cards().Upsert(Linear(BoardCardsHarness.Work, title: "Login times out on SSO", key: "PLAT-7"), Token)).Value;   // the issue moved teams: a new key, the same id
        var same = (await h.Cards().Upsert(Linear(BoardCardsHarness.Work, title: "Login times out on SSO", key: "PLAT-7"), Token)).Value;
        var detail = await h.Detail(card);

        Assert.Equal((card, true, false), (moved.Card.Id, moved.Changed, same.Changed));
        Assert.Equal(card, Assert.Single(await h.AllCards()).Id);
        Assert.Equal(("PLAT-7", "Login times out on SSO", "In Review", true, Pr1, 4L), (detail.Card.IssueKey, detail.Card.Title, detail.Card.Column, detail.Card.HandsOff, detail.Card.PrimaryPr, detail.Card.Version));
        Assert.Equal(BoardCardsHarness.Issue, detail.Card.Source?.Identity);
        Assert.Equal(("pr", Pr1, true), (Assert.Single(detail.Links).Kind, detail.Links[0].Reference, detail.Links[0].Primary));
        Assert.Equal(1, h.Count(EventTypes.BoardCardUpdated));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task The_same_issue_on_another_board_is_another_card_and_another_issue_is_another_card()
    {
        var h = await BoardCardsHarness.Start();

        var work = (await h.Cards().Upsert(Linear(BoardCardsHarness.Work), Token)).Value.Card;
        var bugs = (await h.Cards().Upsert(Linear(BoardCardsHarness.Bugs), Token)).Value.Card;
        var other = (await h.Cards().Upsert(Linear(BoardCardsHarness.Work, BoardCardsHarness.OtherIssue, key: "AW-13"), Token)).Value.Card;

        Assert.Equal(3, new[] { work.Id, bugs.Id, other.Id }.Distinct().Count());
        Assert.Equal(3, (await h.AllCards()).Count);
        Assert.Equal(("acme", BoardCardSource.Linear), (work.Source?.Workspace, work.Source?.Kind));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Linking_what_another_card_holds_is_a_conflict_on_the_asking_card_and_merges_nothing()
    {
        var h = await BoardCardsHarness.Start();
        var holder = (await h.Cards().Upsert(Linear(BoardCardsHarness.Work), Token)).Value.Card.Id;
        var asking = (await h.Cards().Upsert(Linear(BoardCardsHarness.Work, BoardCardsHarness.OtherIssue, key: "AW-13"), Token)).Value.Card.Id;
        _ = (await h.Cards().Link(new BoardCardLinking(holder, BoardCardLinkKind.Pr, Pr1, Primary: true), Token)).Value;

        var refused = await h.Cards().Link(new BoardCardLinking(asking, BoardCardLinkKind.Pr, Pr1, Primary: true, "run:r9"), Token);
        var twice = await h.Cards().Link(new BoardCardLinking(asking, BoardCardLinkKind.Pr, Pr1, Primary: true, "run:r9"), Token);
        var asked = await h.Detail(asking);
        var held = await h.Detail(holder);

        Assert.Equal((SindriErrors.CardLinkConflict.Code, "SND-CARD-001"), (refused.Error.Code, twice.Error.Code));
        Assert.Contains(holder.Value, refused.Error.Message, StringComparison.Ordinal);
        Assert.Equal(1, h.Count(EventTypes.BoardCardLinkConflicted));   // the second ask records nothing more
        var conflict = Assert.Single(asked.Card.Conflicts ?? []);
        Assert.Equal(("pr:" + Pr1, holder, "run:r9"), (conflict.Target, conflict.HeldBy, conflict.From));
        Assert.Null(asked.Card.PrimaryPr);
        Assert.Empty(asked.Links);
        Assert.Equal(BoardCardChange.LinkConflict, asked.History[^1].Change);
        Assert.Equal((Pr1, 2L), (held.Card.PrimaryPr, held.Card.Version));
        Assert.Null(held.Card.Conflicts);
        Assert.Equal(2, (await h.AllCards()).Count);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task The_same_work_on_two_boards_shares_a_link()
    {
        var h = await BoardCardsHarness.Start();
        var work = (await h.Cards().Upsert(Linear(BoardCardsHarness.Work), Token)).Value.Card.Id;
        var bugs = (await h.Cards().Upsert(Linear(BoardCardsHarness.Bugs), Token)).Value.Card.Id;
        _ = (await h.Cards().Link(new BoardCardLinking(work, BoardCardLinkKind.Pr, Pr1, Primary: true), Token)).Value;

        var shared = await h.Cards().Link(new BoardCardLinking(bugs, BoardCardLinkKind.Pr, Pr1, Primary: true), Token);

        Assert.True(shared.IsSuccess, shared.IsError ? shared.Error.ToString() : null);
        Assert.Equal(Pr1, (await h.Detail(bugs)).Card.PrimaryPr);
        Assert.Equal(0, h.Count(EventTypes.BoardCardLinkConflicted));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_reverted_fix_reopens_the_same_card_once_with_the_revert_as_the_reason()
    {
        var h = await BoardCardsHarness.Start();
        var card = (await h.Cards().Upsert(Linear(BoardCardsHarness.Work), Token)).Value.Card.Id;
        _ = (await h.Cards().Link(new BoardCardLinking(card, BoardCardLinkKind.Pr, Pr1, Primary: true), Token)).Value;
        await h.Record(EventTypes.BoardCardMoved, new BoardCardMoved(card, "Done", Version: 3), "done");
        var reverted = BoardCardRules.RevertedPr("JThorare/Agentic-Workflow", "revert-101-fix/login");   // what a merged revert PR's head branch says

        // why: the branch above is of GitHub's revert form
        var reopened = (await h.Cards().ReopenReverted(reverted!, Revert, Token)).Value;
        var twice = (await h.Cards().ReopenReverted(Pr1, Revert, Token)).Value;
        var detail = await h.Detail(card);

        Assert.Equal(Pr1, reverted);
        Assert.Equal((card, true), (Assert.Single(reopened).Card.Id, reopened[0].Changed));
        Assert.False(Assert.Single(twice).Changed);
        Assert.Equal(1, h.Count(EventTypes.BoardCardReopened));
        Assert.Equal(card, Assert.Single(await h.AllCards()).Id);
        Assert.Equal(("In Progress", 4L, Pr1), (detail.Card.Column, detail.Card.Version, detail.Card.PrimaryPr));
        Assert.Equal(("Reverted by " + Revert, Revert), (detail.Card.Reopened?.Reason, detail.Card.Reopened?.RevertPr));
        Assert.Equal([Pr1, Revert], detail.Links.Select(static l => l.Reference), StringComparer.Ordinal);
        Assert.Contains(detail.History, static l => l.Change == BoardCardChange.Reopened && l.Reason == "Reverted by " + Revert && l.Column == "In Progress");
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_revert_of_the_revert_that_reopened_a_card_reopens_nothing()
    {
        var h = await BoardCardsHarness.Start();
        var card = (await h.Cards().Upsert(Linear(BoardCardsHarness.Work), Token)).Value.Card.Id;
        _ = (await h.Cards().Link(new BoardCardLinking(card, BoardCardLinkKind.Pr, Pr1, Primary: true), Token)).Value;
        await h.Record(EventTypes.BoardCardMoved, new BoardCardMoved(card, "Done", Version: 3), "done");
        _ = (await h.Cards().ReopenReverted(Pr1, Revert, Token)).Value;
        await h.Record(EventTypes.BoardCardMoved, new BoardCardMoved(card, "Done", Version: 5), "done-again");

        var back = (await h.Cards().ReopenReverted(Revert, "jthorare/agentic-workflow#115", Token)).Value;   // #115 reverts #109, the revert: the fix is back
        var detail = await h.Detail(card);

        Assert.Empty(back);
        Assert.Equal(("Done", 1), (detail.Card.Column, h.Count(EventTypes.BoardCardReopened)));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_revert_of_a_revert_that_once_reopened_the_card_reopens_nothing_after_a_reopen_by_hand()
    {
        var h = await BoardCardsHarness.Start();
        var card = (await h.Cards().Upsert(Linear(BoardCardsHarness.Work), Token)).Value.Card.Id;
        _ = (await h.Cards().Link(new BoardCardLinking(card, BoardCardLinkKind.Pr, Pr1, Primary: true), Token)).Value;
        _ = (await h.Cards().ReopenReverted(Pr1, Revert, Token)).Value;
        _ = (await h.Cards().Reopen(new BoardCardReopening(card, "QA found it again"), Token)).Value;   // the last reopen names no revert now

        var back = (await h.Cards().ReopenReverted(Revert, "jthorare/agentic-workflow#115", Token)).Value;

        Assert.Empty(back);
        Assert.Equal(2, h.Count(EventTypes.BoardCardReopened));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_title_update_that_read_the_card_before_a_primary_pr_change_does_not_block_the_next_one()
    {
        var h = await BoardCardsHarness.Start();
        var card = (await h.Cards().Upsert(Linear(BoardCardsHarness.Work), Token)).Value.Card.Id;
        await h.Boards.CatchUp();
        _ = (await h.Cards().Link(new BoardCardLinking(card, BoardCardLinkKind.Pr, Pr1, Primary: true), Token)).Value;
        _ = (await h.Lagging(waits: 1).Upsert(Linear(BoardCardsHarness.Work, title: "Login times out on SSO"), Token)).Value;   // read the card at version 1

        var second = await h.Cards().Link(new BoardCardLinking(card, BoardCardLinkKind.Pr, Pr2, Primary: true), Token);
        var detail = await h.Detail(card);

        Assert.True(second.IsSuccess, second.IsError ? second.Error.Message : null);
        Assert.Equal((Pr2, 3L, "Login times out on SSO"), (detail.Card.PrimaryPr, detail.Card.Version, detail.Card.Title));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_reopen_by_hand_keeps_a_card_that_never_reached_the_last_column_where_it_is()
    {
        var h = await BoardCardsHarness.Start();
        var card = (await h.Cards().Upsert(Linear(BoardCardsHarness.Work) with { Column = "in review" }, Token)).Value.Card;

        var reopened = (await h.Cards().Reopen(new BoardCardReopening(card.Id, "  QA found it again ", Version: 1), Token)).Value;
        var stale = await h.Cards().Reopen(new BoardCardReopening(card.Id, "again", Version: 1), Token);
        var none = await h.Cards().ReopenReverted("acme/none#1", Revert, Token);

        Assert.Equal(("In Review", "In Review", 2L, "QA found it again"), (card.Column, reopened.Card.Column, reopened.Card.Version, reopened.Card.Reopened?.Reason));
        Assert.Equal((SindriErrors.CardConflict.Code, "SND-CARD-409"), (stale.Error.Code, SindriErrors.CardConflict.Code));
        Assert.Empty(none.Value);   // no card holds that PR
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Two_writers_at_once_give_one_card_and_the_loser_of_a_version_reads_again()
    {
        var h = await BoardCardsHarness.Start();
        var first = (await h.Lagging(waits: 1).Upsert(Linear(BoardCardsHarness.Work), Token)).Value;
        var second = (await h.Lagging(waits: 1).Upsert(Linear(BoardCardsHarness.Work, title: "Another title"), Token)).Value;   // its views don't hold the first one's card yet

        var stored = Assert.Single(await h.AllCards());
        var a = (await h.Lagging(waits: 1).Upsert(Linear(BoardCardsHarness.Work, title: "From A"), Token)).Value;
        var b = (await h.Lagging(waits: 1).Upsert(Linear(BoardCardsHarness.Work, title: "From B"), Token)).Value;   // a title edit keeps the version, so both edits land and the later one reads last
        var card = Assert.Single(await h.AllCards());

        Assert.Equal((true, true, first.Card.Id), (first.Changed, second.Changed, second.Card.Id));   // the losing add reads again and updates the card that won
        Assert.Equal(("Another title", "Another title"), (second.Card.Title, stored.Title));   // it answers with what the views hold
        Assert.Equal(1, h.Count(EventTypes.BoardCardAdded));
        Assert.Equal((1L, 1L), (a.Card.Version, b.Card.Version));
        Assert.Equal(("From B", 1L, 3), (card.Title, card.Version, h.Count(EventTypes.BoardCardUpdated)));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_stale_version_an_unknown_card_an_unknown_board_and_bad_input_are_refused_and_record_nothing()
    {
        var h = await BoardCardsHarness.Start();
        var card = (await h.Cards().Upsert(Linear(BoardCardsHarness.Work), Token)).Value.Card.Id;
        var events = h.Boards.Slice.Store.Events.Count;

        var stale = await h.Cards().Link(new BoardCardLinking(card, BoardCardLinkKind.Run, "r1", Version: 7), Token);
        var noCard = await h.Cards().Link(new BoardCardLinking(BoardCardId.From("crd_none"), BoardCardLinkKind.Run, "r1"), Token);
        var noBoard = await h.Cards().Upsert(Linear(BoardId.From("brd-none")), Token);
        var badPr = await h.Cards().Link(new BoardCardLinking(card, BoardCardLinkKind.Pr, "not a pr"), Token);
        var badPrimary = await h.Cards().Link(new BoardCardLinking(card, BoardCardLinkKind.Run, "r1", Primary: true), Token);
        var badTitle = await h.Cards().Upsert(Linear(BoardCardsHarness.Work, title: "two\nlines"), Token);
        var badColumn = await h.Cards().Upsert(Linear(BoardCardsHarness.Work, BoardCardsHarness.OtherIssue) with { Column = "Nowhere" }, Token);

        Assert.Equal(SindriErrors.CardConflict.Code, stale.Error.Code);
        Assert.Equal((SindriErrors.CardNotFound.Code, "SND-CARD-404"), (noCard.Error.Code, SindriErrors.CardNotFound.Code));
        Assert.Equal(SindriErrors.BoardNotFound.Code, noBoard.Error.Code);
        Assert.All([badPr, badPrimary], static r => Assert.Equal(SindriErrors.InvalidInput.Code, r.Error.Code));
        Assert.All([badTitle, badColumn], static r => Assert.Equal(SindriErrors.InvalidInput.Code, r.Error.Code));
        Assert.Equal(events, h.Boards.Slice.Store.Events.Count);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Without_the_lease_it_is_not_running()
    {
        var h = await BoardCardsHarness.Start(lease: false);

        var written = await h.Cards().Upsert(Linear(BoardCardsHarness.Work), Token);

        Assert.Equal(SindriErrors.NotRunning.Code, written.Error.Code);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Views_stalled_or_rebuilding_refuse_fresh_and_holding_writes_at_once()
    {
        var rebuilding = await BoardCardsHarness.Start();
        rebuilding.Boards.Views.Progress.RequestRebuild();

        var upsertRebuilding = await rebuilding.Cards().Upsert(Linear(BoardCardsHarness.Work), Token);
        var reopenRebuilding = await rebuilding.Cards().ReopenReverted(Pr1, Revert, Token);

        var stalled = await BoardCardsHarness.Start();
        stalled.Boards.Views.Publish(stalledAt: 1);

        var upsertStalled = await stalled.Cards().Upsert(Linear(BoardCardsHarness.Work), Token);
        var reopenStalled = await stalled.Cards().ReopenReverted(Pr1, Revert, Token);

        Assert.All([upsertRebuilding, upsertStalled], static r => Assert.True(r.IsError));
        Assert.Equal((SindriErrors.ViewsRebuilding.Code, SindriErrors.ViewsRebuilding.Code), (upsertRebuilding.Error.Code, reopenRebuilding.Error.Code));
        Assert.Equal((SindriErrors.ViewsStalled.Code, SindriErrors.ViewsStalled.Code), (upsertStalled.Error.Code, reopenStalled.Error.Code));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_stale_primary_link_race_refuses_409_without_leaving_an_orphaned_link()
    {
        var h = await BoardCardsHarness.Start();
        var cardA = (await h.Cards().Upsert(Linear(BoardCardsHarness.Work), Token)).Value.Card.Id;
        var cardB = (await h.Cards().Upsert(Linear(BoardCardsHarness.Work, BoardCardsHarness.OtherIssue, key: "AW-13"), Token)).Value.Card.Id;
        await h.Boards.CatchUp();

        var winner = await h.Cards().Link(new BoardCardLinking(cardA, BoardCardLinkKind.Pr, Pr1, Primary: true, Version: 1), Token);
        var loser = await h.Lagging(waits: 1).Link(new BoardCardLinking(cardA, BoardCardLinkKind.Pr, Pr2, Primary: true, Version: 1), Token);
        var other = await h.Cards().Link(new BoardCardLinking(cardB, BoardCardLinkKind.Pr, Pr2, Primary: true), Token);

        Assert.True(winner.IsSuccess, winner.IsError ? winner.Error.ToString() : null);
        Assert.Equal(SindriErrors.CardConflict.Code, loser.Error.Code);
        Assert.True(other.IsSuccess, other.IsError ? other.Error.ToString() : null);
        Assert.Equal(Pr1, (await h.Detail(cardA)).Card.PrimaryPr);
        Assert.Equal([Pr1], (await h.Detail(cardA)).Links.Select(static l => l.Reference), StringComparer.Ordinal);
        Assert.Equal(Pr2, (await h.Detail(cardB)).Card.PrimaryPr);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Concurrent_primary_pr_and_hand_reopen_serialize_on_the_shared_version_key()
    {
        var h = await BoardCardsHarness.Start();
        var card = (await h.Cards().Upsert(Linear(BoardCardsHarness.Work) with { Column = "Done" }, Token)).Value.Card.Id;
        await h.Boards.CatchUp();

        var primary = await h.Cards().Link(new BoardCardLinking(card, BoardCardLinkKind.Pr, Pr1, Primary: true, Version: 1), Token);
        var staleReopen = await h.Lagging(waits: 1).Reopen(new BoardCardReopening(card, "QA regression", Version: 1), Token);
        var replaced = await h.Cards().Link(new BoardCardLinking(card, BoardCardLinkKind.Pr, Pr2, Primary: true, Version: 2), Token);
        var retryReopen = await h.Lagging(waits: 1).Reopen(new BoardCardReopening(card, "QA regression"), Token);
        var detail = await h.Detail(card);

        Assert.True(primary.IsSuccess, primary.IsError ? primary.Error.ToString() : null);
        Assert.Equal(SindriErrors.CardConflict.Code, staleReopen.Error.Code);
        Assert.True(replaced.IsSuccess, replaced.IsError ? replaced.Error.ToString() : null);
        Assert.True(retryReopen.IsSuccess, retryReopen.IsError ? retryReopen.Error.ToString() : null);
        Assert.Equal((4L, Pr2, "In Progress", "QA regression"), (detail.Card.Version, detail.Card.PrimaryPr, detail.Card.Column, detail.Card.Reopened?.Reason));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Retrying_a_revert_reopen_after_reopened_committed_without_its_link_links_the_revert_pr()
    {
        var h = await BoardCardsHarness.Start();
        var card = (await h.Cards().Upsert(Linear(BoardCardsHarness.Work), Token)).Value.Card.Id;
        _ = (await h.Cards().Link(new BoardCardLinking(card, BoardCardLinkKind.Pr, Pr1, Primary: true), Token)).Value;
        await h.Record(EventTypes.BoardCardMoved, new BoardCardMoved(card, "Done", Version: 3), "done");
        await h.Record(EventTypes.BoardCardReopened, new BoardCardReopened(card, "In Progress", "Reverted by " + Revert, Revert, Version: 4), "board.card.reopened:partial");
        await h.Boards.CatchUp();

        var retry = (await h.Cards().Reopen(new BoardCardReopening(card, "Reverted by " + Revert, Revert), Token)).Value;
        var again = (await h.Cards().Reopen(new BoardCardReopening(card, "Reverted by " + Revert, Revert), Token)).Value;
        var detail = await h.Detail(card);

        Assert.Equal((true, false), (retry.Changed, again.Changed));
        Assert.Equal(1, h.Count(EventTypes.BoardCardReopened));
        Assert.Equal([Pr1, Revert], detail.Links.Select(static l => l.Reference), StringComparer.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Toggling_a_card_title_within_one_clock_tick_succeeds_without_stale_key_collision()
    {
        var h = await BoardCardsHarness.Start();
        var added = await h.Cards().Upsert(Linear(BoardCardsHarness.Work, title: "Title A"), Token);
        var toB = await h.Cards().Upsert(Linear(BoardCardsHarness.Work, title: "Title B"), Token);
        var backToA = await h.Cards().Upsert(Linear(BoardCardsHarness.Work, title: "Title A"), Token);
        var backToB = await h.Cards().Upsert(Linear(BoardCardsHarness.Work, title: "Title B"), Token);
        var detail = await h.Detail(added.Value.Card.Id);

        Assert.All([added, toB, backToA, backToB], static r => Assert.True(r.IsSuccess && r.Value.Changed, r.IsError ? r.Error.ToString() : "not changed"));
        Assert.Equal(("Title B", 3), (detail.Card.Title, h.Count(EventTypes.BoardCardUpdated)));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Invalid_workspace_is_refused_and_valid_workspace_is_scrubbed()
    {
        var h = await BoardCardsHarness.Start();
        var before = h.Boards.Slice.Store.Events.Count;

        Assert.Null(BoardCardIds.Linear(BoardCardsHarness.Issue, "acme\nreopened 2026-01-01 00:00:00Z  fake"));
        Assert.Null(BoardCardIds.Linear(BoardCardsHarness.Issue, new string('a', 101)));

        var newline = await h.Cards().Upsert(new BoardCardUpsert(BoardCardsHarness.Work, new BoardCardSource(BoardCardSource.Linear, BoardCardsHarness.Issue, "acme\nfake"), "Login"), Token);
        var tooLong = await h.Cards().Upsert(new BoardCardUpsert(BoardCardsHarness.Work, new BoardCardSource(BoardCardSource.Linear, BoardCardsHarness.Issue, new string('a', 101)), "Login"), Token);
        Assert.All([newline, tooLong], static r => Assert.Equal(SindriErrors.InvalidInput.Code, r.Error.Code));
        Assert.Equal(before, h.Boards.Slice.Store.Events.Count);

        var scrubbed = await h.Cards(new ReplacingScrubber("ghp_secret", "[REDACTED]"))
            .Upsert(new BoardCardUpsert(BoardCardsHarness.Work, new BoardCardSource(BoardCardSource.Linear, BoardCardsHarness.Issue, "acme ghp_secret"), "Login"), Token);

        Assert.True(scrubbed.IsSuccess, scrubbed.IsError ? scrubbed.Error.ToString() : null);
        Assert.Equal("acme [REDACTED]", scrubbed.Value.Card.Source?.Workspace);
        Assert.Equal("acme [REDACTED]", (await h.Detail(scrubbed.Value.Card.Id)).Card.Source?.Workspace);

        var blank = await h.Cards().Upsert(new BoardCardUpsert(BoardCardsHarness.Work, new BoardCardSource(BoardCardSource.Linear, "33333333-3333-4333-8333-333333333333", "   "), "Blank ws"), Token);
        Assert.True(blank.IsSuccess, blank.IsError ? blank.Error.ToString() : null);
        Assert.Null(blank.Value.Card.Source?.Workspace);
    }
}
