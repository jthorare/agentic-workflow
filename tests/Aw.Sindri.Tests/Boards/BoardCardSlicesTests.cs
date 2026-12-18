using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Features.Boards;
using Aw.Sindri.Host.Catalog;
using Aw.Sindri.Testing.Boards;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.Boards;

/// <summary>
/// The card slices (issue 5247): the writes are the owner's, so an agent session and no caller get SND-AUTH-002 while a session may read a card; work with no ticket gets one
/// card per local key, and one per command without a key; a Linear issue is named by its id, never by its key.
/// </summary>
public sealed class BoardCardSlicesTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static UpsertBoardCardService Upsert(BoardCardsHarness h) => new(h.Cards(), h.Boards.Slice.Callers);

    private static GetBoardCardService Read(BoardCardsHarness h) => new(h.Cards(), h.Boards.Views.Progress, h.Boards.Slice.Callers);

    [Fact, Trait("Lane", "unit")]
    public async Task Work_with_no_ticket_gets_one_card_per_local_key()
    {
        var h = await BoardCardsHarness.Start();
        using var human = h.Boards.Human();

        var first = await Upsert(h).Handle(new UpsertBoardCardRequest(BoardCardsHarness.Work.Value, "Tidy the logs", LocalKey: "tidy-logs"), Token);
        var retry = await Upsert(h).Handle(new UpsertBoardCardRequest(BoardCardsHarness.Work.Value, "Tidy the logs", LocalKey: " tidy-logs "), Token);
        var other = await Upsert(h).Handle(new UpsertBoardCardRequest(BoardCardsHarness.Work.Value, "Tidy the logs", LocalKey: "other"), Token);

        Assert.True(first.IsSuccess, first.IsError ? first.Error.ToString() : null);
        Assert.Equal((true, false, first.Value.Card.Id), (first.Value.Changed, retry.Value.Changed, retry.Value.Card.Id));
        Assert.NotEqual(first.Value.Card.Id, other.Value.Card.Id);
        Assert.Equal((BoardCardSource.Local, BoardCardIds.Local("tidy-logs").Identity), (first.Value.Card.Source?.Kind, first.Value.Card.Source?.Identity));
        Assert.Null(first.Value.Card.IssueKey);
        Assert.Equal(2, (await h.AllCards()).Count);
        Assert.True(first.Value.Accepted.Sequence > 0);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Without_a_key_the_local_id_comes_from_the_command_so_a_run_that_retries_under_one_command_gets_one_card()
    {
        var h = await BoardCardsHarness.Start();
        var caller = A.Caller().Human().Build();
        using var entered = h.Boards.Slice.Callers.Enter(caller);

        var first = await Upsert(h).Handle(new UpsertBoardCardRequest(BoardCardsHarness.Work.Value, "No ticket"), Token);
        var again = await Upsert(h).Handle(new UpsertBoardCardRequest(BoardCardsHarness.Work.Value, "No ticket"), Token);

        var expected = BoardCardIds.For(BoardCardsHarness.Work, BoardCardIds.Local(caller.CommandId.Value.ToString("N", System.Globalization.CultureInfo.InvariantCulture)));
        Assert.Equal((expected, expected, false), (first.Value.Card.Id, again.Value.Card.Id, again.Value.Changed));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_linear_issue_is_named_by_its_id_and_never_by_its_key()
    {
        var h = await BoardCardsHarness.Start();
        using var human = h.Boards.Human();

        var byKey = await Upsert(h).Handle(new UpsertBoardCardRequest(BoardCardsHarness.Work.Value, "Title", LinearIssue: "AW-12"), Token);
        var both = await Upsert(h).Handle(new UpsertBoardCardRequest(BoardCardsHarness.Work.Value, "Title", LinearIssue: BoardCardsHarness.Issue, LocalKey: "k"), Token);
        var badBoard = await Upsert(h).Handle(new UpsertBoardCardRequest("not a board", "Title"), Token);
        var byId = await Upsert(h).Handle(new UpsertBoardCardRequest(BoardCardsHarness.Work.Value, "Title", "linear:issue/" + BoardCardsHarness.Issue, "AW-12", "acme"), Token);

        Assert.All([byKey, both, badBoard], static r => Assert.Equal(SindriErrors.InvalidInput.Code, r.Error.Code));
        Assert.Contains("not by its key", byKey.Error.Message, StringComparison.Ordinal);
        Assert.Equal((BoardCardsHarness.Issue, "acme", "AW-12"), (byId.Value.Card.Source?.Identity, byId.Value.Card.Source?.Workspace, byId.Value.Card.IssueKey));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task An_agent_session_and_no_caller_are_refused_every_write_and_a_session_may_read()
    {
        var h = await BoardCardsHarness.Start();
        BoardCardResponse made;
        using (h.Boards.Human())
        {
            made = (await Upsert(h).Handle(new UpsertBoardCardRequest(BoardCardsHarness.Work.Value, "Title", LocalKey: "k"), Token)).Value;
        }

        var card = made.Card.Id.Value;
        await h.Boards.CatchUp();
        var events = h.Boards.Slice.Store.Events.Count;
        var nobodyWrite = await Upsert(h).Handle(new UpsertBoardCardRequest(BoardCardsHarness.Work.Value, "Title", LocalKey: "k2"), Token);
        var nobodyRead = await Read(h).Handle(new GetBoardCardRequest(card), Token);

        using var session = h.Boards.Session();
        var add = await Upsert(h).Handle(new UpsertBoardCardRequest(BoardCardsHarness.Work.Value, "Title", LocalKey: "k2"), Token);
        var link = await new LinkBoardCardService(h.Cards(), new FakeCardAutomationGate(), h.Boards.Slice.Callers).Handle(new LinkBoardCardRequest(card, BoardCardLinkKind.Run, "r1"), Token);
        var reopen = await new ReopenBoardCardService(h.Cards(), new FakeCardAutomationGate(), h.Boards.Slice.Callers).Handle(new ReopenBoardCardRequest(card, "again"), Token);
        var read = await Read(h).Handle(new GetBoardCardRequest(card), Token);
        var missing = await Read(h).Handle(new GetBoardCardRequest("crd_none"), Token);

        Assert.All([nobodyWrite, add, link, reopen], static r => Assert.Equal((SindriErrors.AuthRefused.Code, "SND-AUTH-002"), (r.Error.Code, SindriErrors.AuthRefused.Code)));
        Assert.Equal(SindriErrors.AuthRefused.Code, nobodyRead.Error.Code);
        Assert.Equal(events, h.Boards.Slice.Store.Events.Count);
        Assert.True(read.IsSuccess, read.IsError ? read.Error.ToString() : null);
        Assert.Equal((made.Card.Id, BoardCardChange.Added), (read.Value.Card.Id, Assert.Single(read.Value.History).Change));
        Assert.Equal(SindriErrors.CardNotFound.Code, missing.Error.Code);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_service_caller_is_refused_every_card_write_with_snd_auth_002()
    {
        var h = await BoardCardsHarness.Start();
        BoardCardResponse made;
        using (h.Boards.Human())
        {
            made = (await Upsert(h).Handle(new UpsertBoardCardRequest(BoardCardsHarness.Work.Value, "Title", LocalKey: "k-svc"), Token)).Value;
        }

        var card = made.Card.Id.Value;
        await h.Boards.CatchUp();
        var events = h.Boards.Slice.Store.Events.Count;
        using var service = h.Boards.Slice.Callers.EnterService("board-pr-sweep");

        var add = await Upsert(h).Handle(new UpsertBoardCardRequest(BoardCardsHarness.Work.Value, "Title", LocalKey: "k-svc-2"), Token);
        var link = await new LinkBoardCardService(h.Cards(), h.Gate(), h.Boards.Slice.Callers).Handle(new LinkBoardCardRequest(card, BoardCardLinkKind.Run, "r1"), Token);
        var reopen = await new ReopenBoardCardService(h.Cards(), h.Gate(), h.Boards.Slice.Callers).Handle(new ReopenBoardCardRequest(card, "again"), Token);

        Assert.All([add, link, reopen], static r => Assert.Equal(SindriErrors.AuthRefused.Code, r.Error.Code));
        Assert.Equal(events, h.Boards.Slice.Store.Events.Count);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task The_owner_can_upsert_link_and_reopen_a_card_and_every_event_carries_the_human_actor()
    {
        var h = await BoardCardsHarness.Start();
        var before = h.Boards.Slice.Store.Events.Count;
        using var human = h.Boards.Human();

        var added = await Upsert(h).Handle(new UpsertBoardCardRequest(BoardCardsHarness.Work.Value, "Login times out", LocalKey: "owner-card"), Token);
        var card = added.Value.Card.Id.Value;
        var linked = await new LinkBoardCardService(h.Cards(), h.Gate(), h.Boards.Slice.Callers)
            .Handle(new LinkBoardCardRequest(card, BoardCardLinkKind.Pr, "jthorare/agentic-workflow#101", Primary: true, From: "run:r1"), Token);
        var reopened = await new ReopenBoardCardService(h.Cards(), h.Gate(), h.Boards.Slice.Callers)
            .Handle(new ReopenBoardCardRequest(card, "QA regression"), Token);

        var written = h.Boards.Slice.Store.Events.Skip(before).ToList();
        Assert.All([added, linked, reopened], static r => Assert.True(r.IsSuccess && r.Value.Changed, r.IsError ? r.Error.ToString() : "not changed"));
        Assert.Equal(
            [EventTypes.BoardCardAdded, EventTypes.BoardCardPrBound, EventTypes.BoardCardLinked, EventTypes.BoardCardReopened],
            written.Select(static e => e.Envelope.Type), StringComparer.Ordinal);
        Assert.All(written, static e => Assert.StartsWith("human:", e.Envelope.Actor, StringComparison.Ordinal));
    }

    [Fact, Trait("Lane", "unit")]
    public void The_card_writes_are_desk_rows_a_session_may_not_run()
    {
        var rows = BoardRows.All.Where(static r => r.Route?.StartsWith("/sindri/board-cards", StringComparison.Ordinal) == true).ToList();

        Assert.Equal(["UpsertBoardCard", "LinkBoardCard", "ReopenBoardCard", "SetBoardCardHandsOff", "MoveBoardCard"], rows.Select(static r => r.Action.Value), StringComparer.Ordinal);
        Assert.All(rows, static r => Assert.Equal((ActionClass.Desk, false, true), (r.Class, r.SessionOk, r.ReadsViews)));
    }
}
