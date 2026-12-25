using Aw.Kernel;
using Aw.Kernel.Data;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Infrastructure.Ledger;
using Aw.Sindri.Infrastructure.Workflow;
using Microsoft.Data.Sqlite;

namespace Aw.Sindri.Infrastructure.Boards;

internal sealed class SqliteCardWakes(LedgerDatabase database) : ICardWakes
{
    private const int Since = 35;   // migration card_wake; an older file has no queue
    private const int MaxMessages = 32;
    private const int MaxBytes = 1_048_576;
    private const string Columns = "SELECT card_id,request_id,request_hash,payload,state FROM card_wake ";

    public ValueTask<Result<CardWakeAdded>> Add(NewCardWake wake, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(wake);
        return RecipeSessions.Write(database, async ValueTask<Result<CardWakeAdded>> (session, ct) =>
        {
            var same = await ByRequest(session, wake.Request, ct).ConfigureAwait(false);
            if (same.IsError)
            {
                return same.Error;
            }

            if (same.Value is { } first)
            {
                return first.Card == wake.Card && string.Equals(first.Hash, wake.Hash, StringComparison.Ordinal)
                    ? new CardWakeAdded(first, Known: true)
                    : SindriErrors.WakeRequestIdReused.With("That request id was used for another message (fix: send a new id)");
            }

            return await Keep(session, wake, ct).ConfigureAwait(false);
        }, cancellationToken);
    }

    public ValueTask<Result<CardWake?>> Take(BoardCardId card, bool ownerOnly, CancellationToken cancellationToken) =>
        RecipeSessions.Write(database, async ValueTask<Result<CardWake?>> (session, ct) =>
        {
            var next = await RecipeSessions.First(session, new SqlStatement(
                Columns + "WHERE card_id=$card AND state='waiting' " +
                "AND ($owner=0 OR source IN ('owner','phone')) " +
                "AND NOT EXISTS (SELECT 1 FROM card_wake WHERE card_id=$card AND state IN ('dispatched','uncertain')) ORDER BY seq LIMIT 1",
                c => c.Bind("$card", card.Value).Bind("$owner", ownerOnly ? 1L : 0L)), Mapper.Instance, ct).ConfigureAwait(false);
            if (next.IsError || next.Value is null)
            {
                return next;
            }

            var taken = await Move(session, next.Value.Request, "dispatched", ct).ConfigureAwait(false);
            return taken.IsError ? taken.Error : next.Value with { State = CardWakeState.Dispatched };
        }, cancellationToken);

    public ValueTask<Result<Unit>> Settle(string request, bool proven, CancellationToken cancellationToken) =>
        RecipeSessions.Write(database, async ValueTask<Result<Unit>> (session, ct) =>
        {
            var ended = await RecipeSessions.Execute(session, new SqlStatement(
                "UPDATE card_wake SET state=$state WHERE request_id=$request AND state='dispatched'",
                c => c.Bind("$state", proven ? "delivered" : "uncertain").Bind("$request", request)), ct).ConfigureAwait(false);
            return ended.IsError ? ended.Error : Unit.Value;
        }, cancellationToken);

    public ValueTask<Result<Unit>> Requeue(string request, CancellationToken cancellationToken) =>
        RecipeSessions.Write(database, async ValueTask<Result<Unit>> (session, ct) =>
        {
            var back = await RecipeSessions.Execute(session, new SqlStatement(
                "UPDATE card_wake SET state='waiting' WHERE request_id=$request AND state='dispatched'",
                c => c.Bind("$request", request)), ct).ConfigureAwait(false);
            return back.IsError ? back.Error : Unit.Value;
        }, cancellationToken);

    public ValueTask<Result<CardWake?>> Find(string request, CancellationToken cancellationToken) =>
        RecipeSessions.Read<CardWake?>(database, Since, default, (session, ct) => ByRequest(session, request, ct), cancellationToken);

    public ValueTask<Result<IReadOnlyList<CardWake>>> Open(BoardCardId card, CancellationToken cancellationToken) =>
        RecipeSessions.Read<IReadOnlyList<CardWake>>(database, Since, [], (session, ct) => RecipeSessions.List(session, new SqlStatement(
            Columns + "WHERE card_id=$card AND state IN ('waiting','dispatched','uncertain') ORDER BY seq", c => c.Bind("$card", card.Value)), Mapper.Instance, ct), cancellationToken);

    public ValueTask<Result<CardWake>> Cancel(string request, CancellationToken cancellationToken) =>
        RecipeSessions.Write(database, async ValueTask<Result<CardWake>> (session, ct) =>
        {
            var found = await ByRequest(session, request, ct).ConfigureAwait(false);
            if (found.IsError)
            {
                return found.Error;
            }

            switch (found.Value)
            {
                case null:
                    return SindriErrors.WakeUnknownMessage.With("No message with that request id");
                case { State: CardWakeState.Cancelled }:
                    return found.Value;
                case { State: not CardWakeState.Waiting }:
                    return SindriErrors.WakeAlreadySent.With("That message is sent already");
                default:
                    var cancelled = await Move(session, request, "cancelled", ct).ConfigureAwait(false);
                    return cancelled.IsError ? cancelled.Error : found.Value with { State = CardWakeState.Cancelled };
            }
        }, cancellationToken);

    public ValueTask<Result<bool>> Release(BoardCardId card, string request, CancellationToken cancellationToken) =>
        RecipeSessions.Write(database, async ValueTask<Result<bool>> (session, ct) =>
        {
            // A released row is written again with the same state, so that a second release answers the same.
            var released = await RecipeSessions.Execute(session, new SqlStatement(
                "UPDATE card_wake SET state='released' WHERE request_id=$request AND card_id=$card AND state IN ('uncertain','released')",
                c => c.Bind("$request", request).Bind("$card", card.Value)), ct).ConfigureAwait(false);
            return released.IsError ? released.Error : released.Value == 1;
        }, cancellationToken);

    public ValueTask<Result<int>> Restarted(CancellationToken cancellationToken) =>
        RecipeSessions.Write(database, async ValueTask<Result<int>> (session, ct) =>
            await RecipeSessions.Execute(session, new SqlStatement("UPDATE card_wake SET state='uncertain' WHERE state='dispatched'", static _ => { }), ct)
                .ConfigureAwait(false), cancellationToken);

    private static async ValueTask<Result<CardWakeAdded>> Keep(ISqliteSession session, NewCardWake wake, CancellationToken ct)
    {
        var keyed = await RecipeSessions.First(session, new SqlStatement(Columns + "WHERE card_id=$card AND event_key=$key",
            c => c.Bind("$card", wake.Card.Value).Bind("$key", wake.EventKey)), Mapper.Instance, ct).ConfigureAwait(false);   // no key matches no row
        if (keyed.IsError)
        {
            return keyed.Error;
        }

        if (keyed.Value is { } first)
        {
            return new CardWakeAdded(first, Known: true);
        }

        var room = await Room(session, wake, ct).ConfigureAwait(false);
        if (room.IsError)
        {
            return room.Error;
        }

        var kept = await RecipeSessions.Execute(session, new SqlStatement(
            "INSERT INTO card_wake(card_id,request_id,event_key,request_hash,payload,source) VALUES ($card,$request,$key,$hash,$payload,$source)",
            c => c.Bind("$card", wake.Card.Value).Bind("$request", wake.Request).Bind("$key", wake.EventKey).Bind("$hash", wake.Hash).Bind("$payload", wake.Payload)
                .Bind("$source", wake.Source)), ct)
            .ConfigureAwait(false);
        return kept.IsError ? kept.Error : new CardWakeAdded(new CardWake(wake.Card, wake.Request, wake.Hash, wake.Payload, CardWakeState.Waiting), Known: false);
    }

    private static async ValueTask<Result<Unit>> Room(ISqliteSession session, NewCardWake wake, CancellationToken ct)
    {
        var uncertain = await RecipeSessions.Exists(session, new SqlStatement(
            "SELECT EXISTS (SELECT 1 FROM card_wake WHERE card_id=$card AND state='uncertain')", c => c.Bind("$card", wake.Card.Value)), ct).ConfigureAwait(false);
        if (uncertain.IsError || uncertain.Value)
        {
            return uncertain.IsError ? uncertain.Error : SindriErrors.WakeUncertainEarlier.With("An earlier message to this card is uncertain (fix: look at the terminal, then release it)");
        }

        var full = await RecipeSessions.Exists(session, new SqlStatement(
            "SELECT EXISTS (SELECT count(*) FROM card_wake WHERE card_id=$card AND state IN ('waiting','dispatched') " +
            "HAVING count(*) >= $messages OR coalesce(sum(length(CAST(payload AS BLOB))),0) + length(CAST($payload AS BLOB)) > $bytes)",
            c => c.Bind("$card", wake.Card.Value).Bind("$payload", wake.Payload).Bind("$messages", MaxMessages).Bind("$bytes", MaxBytes)), ct).ConfigureAwait(false);
        if (full.IsError || full.Value)
        {
            return full.IsError ? full.Error : SindriErrors.WakeQueueFull.With("The queue of the card is full: 32 messages or 1 MiB (fix: wait until the agent has taken one)");
        }

        return Unit.Value;
    }

    private static ValueTask<Result<CardWake?>> ByRequest(ISqliteSession session, string request, CancellationToken ct) =>
        RecipeSessions.First(session, new SqlStatement(Columns + "WHERE request_id=$request", c => c.Bind("$request", request)), Mapper.Instance, ct);

    private static ValueTask<Result<int>> Move(ISqliteSession session, string request, string state, CancellationToken ct) =>
        RecipeSessions.Execute(session, new SqlStatement("UPDATE card_wake SET state=$state WHERE request_id=$request",
            c => c.Bind("$state", state).Bind("$request", request)), ct);

    private sealed class Mapper : IRowMapper<CardWake>
    {
        internal static readonly Mapper Instance = new();

        public CardWake Map(SqliteDataReader reader) =>
            new(BoardCardId.From(reader.GetString(0)), reader.GetString(1), reader.GetString(2), reader.GetString(3),
                Enum.Parse<CardWakeState>(reader.GetString(4), ignoreCase: true));
    }
}
