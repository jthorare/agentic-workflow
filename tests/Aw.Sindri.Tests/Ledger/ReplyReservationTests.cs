using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Lease;
using Aw.Sindri.Infrastructure.Ledger;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.Ledger;

public sealed class ReplyReservationTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact, Trait("Lane", "integration")]
    public async Task A_crash_keeps_the_destination_until_inspected_and_drained()
    {
        using var home = new TempHome();
        var (h, ledger, grant, replies) = await Start(home);
        var card = BoardCardId.From("crd-1");
        var added = new BoardCardAdded(card, BoardId.From("brd-1"), "Todo", "Test", IssueKey: null, PrimaryPr: null);
        var entry = h.Events.Entry(EventTypes.BoardCardAdded, added, "board.card.added:crd-1");
        Assert.True((await ledger.Append(entry, grant, Token)).IsSuccess);
        var id = BoardReplyId.From("11111111-1111-4111-8111-111111111111");
        var request = new BoardCardReplyRequested(card, id, "human", "launch", "question", "session", "hash", 1, "opaque");
        var target = new ReplyDestination("session", "opaque", 1);
        var path = Path.Combine(home.Path, "ledger.db");
        using (var held = replies.Open(request).Value)
        {
            Assert.True(replies.Open(request).IsError);
            LedgerFileTests.Execute(path, "CREATE TRIGGER stop_claim AFTER INSERT ON reply_reservations BEGIN SELECT RAISE(ABORT, 'interrupted'); END");
            Assert.True((await held.Claim(target, grant, Token)).IsError);
            Assert.Equal(1, (await ledger.Head(Token)).Value);
            LedgerFileTests.Execute(path, "DROP TRIGGER stop_claim");
            var claim = await held.Claim(target, grant, Token);
            Assert.True(claim.IsSuccess, claim.IsError ? claim.Error.Message : null);
            Assert.False(claim.Value.AlreadyRecorded);
        }

        var next = request with { ReplyId = BoardReplyId.From("22222222-2222-4222-8222-222222222222") };
        using var competitor = replies.Open(next).Value;
        Assert.True((await competitor.Claim(target, grant, Token)).IsError);
        using var restart = replies.Open(request).Value;
        Assert.True((await restart.Claim(target, grant, Token)).Value.AlreadyRecorded);
        Assert.True((await restart.Reconcile(new ReplyInspection("human:cli", Inspected: true, static (_, _, _) => ValueTask.FromResult(false)), grant, Token)).IsError);
        Assert.True((await restart.Reconcile(new ReplyInspection("human:cli", Inspected: true, static (key, seq, _) => ValueTask.FromResult(key.StartsWith("board.card.reply.requested:", StringComparison.Ordinal) && seq == 2)), grant, Token)).IsSuccess);
        Assert.False((await competitor.Claim(target, grant, Token)).Value.AlreadyRecorded);
        LedgerFileTests.Execute(path, "CREATE TRIGGER stop_release AFTER DELETE ON reply_reservations BEGIN SELECT RAISE(ABORT, 'interrupted'); END");
        Assert.True((await competitor.Reject("invalid_choice", grant, Token)).IsError);
        Assert.Null((await competitor.Outcome(Token)).Value);
        LedgerFileTests.Execute(path, "DROP TRIGGER stop_release");
        Assert.True((await competitor.Reject("invalid_choice", grant, Token)).IsSuccess);
        Assert.Equal(EventTypes.BoardCardReplyRejected, (await competitor.Outcome(Token)).Value?.Envelope.Type);
        Assert.Null((await ledger.Latest(EventTypes.BoardCardReplied, Token)).Value);
    }

    [Theory, Trait("Lane", "integration")]
    [InlineData(true)]
    [InlineData(false)]
    public async Task One_claim_wins_without_a_projector_and_only_a_confirmation_is_public(bool sameAttempt)
    {
        using var home = new TempHome();
        var (h, ledger, grant, replies) = await Start(home);
        var first = BoardCardId.From("crd-1");
        var second = BoardCardId.From("crd-2");
        foreach (var card in new[] { first, second })
        {
            var added = new BoardCardAdded(card, BoardId.From("brd-1"), "Todo", "Test", IssueKey: null, PrimaryPr: null);
            var entry = h.Events.Entry(EventTypes.BoardCardAdded, added, $"board.card.added:{card.Value}");
            Assert.True((await ledger.Append(entry, grant, Token)).IsSuccess);
        }

        var id = BoardReplyId.From("11111111-1111-4111-8111-111111111111");
        var request = new BoardCardReplyRequested(first, id, "human", "launch", "question", "session", "hash", 1, "opaque");
        var target = new ReplyDestination("session", "opaque", 2);
        var rival = sameAttempt ? request : request with { Card = second, ReplyId = BoardReplyId.From("22222222-2222-4222-8222-222222222222") };
        var results = await Task.WhenAll(Task.Run(() => TryClaim(replies, request, target, grant), Token), Task.Run(() => TryClaim(replies, rival, target, grant), Token));
        var winner = Assert.Single(results.OfType<BoardCardReplyRequested>());
        Assert.Equal(3, (await ledger.Head(Token)).Value);
        using var changed = replies.Open(winner with { Fingerprint = "changed" }).Value;
        Assert.True((await changed.Claim(target, grant, Token)).IsError);
        var other = winner.Card == first ? second : first;
        using var different = replies.Open(winner with { Card = other, Target = "another" }).Value;
        Assert.False((await different.Claim(target with { Canonical = "another" }, grant, Token)).Value.AlreadyRecorded);
        Assert.True((await different.Confirm("private reply", unconfirmed: false, grant, Token)).IsSuccess);
        var recorded = (await different.Outcome(Token)).Value!;
        var visible = PublicEvents.For(recorded, SliceHarness.Json, new PassThroughScrubber(), includeNonPublic: false).Value!;
        Assert.Equal(other.Value, visible.Payload.GetProperty("card").GetString());
        Assert.False(visible.Payload.TryGetProperty("text", out _));
    }

    [Fact, Trait("Lane", "integration")]
    public async Task An_automated_reopen_clears_archived_but_stale_and_hands_off_claims_still_fail()
    {
        using var home = new TempHome();
        var (h, ledger, grant, replies) = await Start(home);
        var card = BoardCardId.From("crd-1");
        var added = new BoardCardAdded(card, BoardId.From("brd-1"), "Todo", "Test", IssueKey: null, PrimaryPr: null);
        var archived = new BoardCardMoved(card, "Done", 2) { Archived = true };
        var reopened = new BoardCardReopened(card, "Todo", "revert", "a/b#1", 3);
        var id = BoardReplyId.From("11111111-1111-4111-8111-111111111111");
        var request = new BoardCardReplyRequested(card, id, "human", "launch", "question", "session", "hash", 2, "opaque");
        var target = new ReplyDestination("session", "opaque", 1);

        _ = (await ledger.Append(h.Events.Entry(EventTypes.BoardCardAdded, added, "board.card.added:crd-1"), grant, Token)).Value;
        _ = (await ledger.Append(h.Events.Entry(EventTypes.BoardCardMoved, archived, "board.card:crd-1:v2"), grant, Token)).Value;
        using (var stale = replies.Open(request).Value)
        {
            Assert.True((await stale.Claim(target, grant, Token)).IsError);
            _ = (await ledger.Append(h.Events.Entry(EventTypes.BoardCardReopened, reopened, "board.card.reopened:crd-1:hash"), grant, Token)).Value;
            Assert.True((await stale.Claim(target, grant, Token)).IsError);
        }

        using var current = replies.Open(request with { ExpectedVersion = 3 }).Value;
        Assert.True((await current.Claim(target with { Fingerprint = "changed" }, grant, Token)).IsError);
        Assert.False((await current.Claim(target, grant, Token)).Value.AlreadyRecorded);
        Assert.True((await current.Reject("moved", grant, Token)).IsSuccess);
        var flags = new BoardCardFlagsSet(card, HandsOff: true, Version: 4);
        _ = (await ledger.Append(h.Events.Entry(EventTypes.BoardCardFlagsSet, flags, "board.card:crd-1:v4"), grant, Token)).Value;
        using var blocked = replies.Open(request with { ExpectedVersion = 4, ReplyId = BoardReplyId.From("22222222-2222-4222-8222-222222222222") }).Value;
        Assert.True((await blocked.Claim(target, grant, Token)).IsError);
    }

    [Fact, Trait("Lane", "integration")]
    public async Task A_restore_that_held_the_card_refuses_a_claim_until_hands_off_is_turned_off()
    {
        using var home = new TempHome();
        var (h, ledger, grant, replies) = await Start(home);
        var card = BoardCardId.From("crd-1");
        var added = new BoardCardAdded(card, BoardId.From("brd-1"), "Todo", "Test", IssueKey: null, PrimaryPr: null);
        var removed = new BoardCardArchiveSet(card, Archived: true, Version: 2);
        var restored = new BoardCardArchiveSet(card, Archived: false, Version: 3) { Hold = "kept by the owner" };
        var request = new BoardCardReplyRequested(card, BoardReplyId.From("11111111-1111-4111-8111-111111111111"), "human", "launch", "question", "session", "hash", 3, "opaque");
        var target = new ReplyDestination("session", "opaque", 1);

        _ = (await ledger.Append(h.Events.Entry(EventTypes.BoardCardAdded, added, "board.card.added:crd-1"), grant, Token)).Value;
        _ = (await ledger.Append(h.Events.Entry(EventTypes.BoardCardArchiveSet, removed, "board.card:crd-1:v2"), grant, Token)).Value;
        _ = (await ledger.Append(h.Events.Entry(EventTypes.BoardCardArchiveSet, restored, "board.card:crd-1:v3"), grant, Token)).Value;
        using (var held = replies.Open(request).Value)
        {
            Assert.True((await held.Claim(target, grant, Token)).IsError);
        }

        var flags = new BoardCardFlagsSet(card, HandsOff: false, Version: 4);
        _ = (await ledger.Append(h.Events.Entry(EventTypes.BoardCardFlagsSet, flags, "board.card:crd-1:v4"), grant, Token)).Value;
        using var released = replies.Open(request with { ExpectedVersion = 4 }).Value;
        var claim = await released.Claim(target, grant, Token);
        Assert.True(claim.IsSuccess, claim.IsError ? claim.Error.Message : null);
    }

    private static async Task<(SliceHarness Harness, SqliteLedger Ledger, LeaseGrant Grant, ReplyReservations Replies)> Start(TempHome home)
    {
        var h = new SliceHarness();
        var probe = new FakeProcessProbe();
        var stores = SqliteStores.Create(home.Path, h.Clock, probe);
        var grant = (await stores.Lease.Acquire(probe.Self(), Token)).Value;
        var ledger = Assert.IsType<SqliteLedger>(stores.Ledger);
        var replies = new ReplyReservations(ledger, h.Events, new FakeSindriHome(home.Path), new PassThroughScrubber());
        return (h, ledger, grant, replies);
    }

    private static async Task<BoardCardReplyRequested?> TryClaim(ReplyReservations replies, BoardCardReplyRequested candidate, ReplyDestination target, LeaseGrant grant)
    {
        var opened = replies.Open(candidate);
        if (opened.IsError)
        {
            return null;
        }

        using var attempt = opened.Value;
        var result = await attempt.Claim(target, grant, Token);
        return result is { IsSuccess: true, Value.AlreadyRecorded: false } ? candidate : null;
    }
}
