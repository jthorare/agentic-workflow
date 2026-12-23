using Aw.Kernel;
using Aw.Kernel.Data;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ledger;

namespace Aw.Sindri.Infrastructure.Ledger;

/// <summary>Runs after the tentative event insert and before commit. A refusal rolls both writes back.</summary>
internal sealed record ReplyMutation(BoardCardReplyRequested Request, ReplyDestination? Destination, long RequestSequence)
{
    private const string ClaimSql = "INSERT INTO reply_reservations(target, card, reply_id, request_seq) " +
        "VALUES ($target, $card, $reply, $seq) ON CONFLICT DO NOTHING ";

    private const string ReleaseSql = "DELETE FROM reply_reservations WHERE target=$target AND card=$card AND reply_id=$reply AND request_seq=$seq ";

    private const string Latest = "SELECT payload_json FROM events INDEXED BY events_reply_card_state " +
        "WHERE type GLOB 'board.card.*' AND json_valid(payload_json) " +
        "AND type IN ($kind) AND json_extract(payload_json, '$.card') = $card " +
        "ORDER BY seq DESC LIMIT 1 ";

    // why: a flag write sets hands-off, and so does a restore that held the card (BoardCardArchiveSet.Hold); the later of the two is the card's flag
    private const string LatestHandsOff = "SELECT CASE type WHEN 'board.card.flags.set' THEN json_extract(payload_json, '$.handsOff') ELSE 1 END " +
        "FROM events INDEXED BY events_reply_card_state " +
        "WHERE type GLOB 'board.card.*' AND json_valid(payload_json) " +
        "AND type IN ('board.card.flags.set','board.card.archive.set') AND json_extract(payload_json, '$.card') = $card " +
        "AND (type='board.card.flags.set' OR json_extract(payload_json, '$.hold') IS NOT NULL) " +
        "ORDER BY seq DESC LIMIT 1 ";

    // Each scalar subquery is one index seek. Target resolution supplies the last observed link sequence.
    internal static readonly string Acceptable = "SELECT EXISTS(SELECT 1 FROM events WHERE idempotency_key=$added) " +
        "AND NOT EXISTS(SELECT 1 FROM events WHERE idempotency_key=$removed) " +
        "AND $version=MAX(COALESCE((SELECT json_extract(payload_json, '$.version') FROM events INDEXED BY events_reply_card_version " +
        "WHERE type IN ('board.card.updated','board.card.moved','board.card.pr.bound','board.card.flags.set','board.card.reopened') " +
        "AND json_valid(payload_json) AND json_extract(payload_json, '$.card')=$card ORDER BY json_extract(payload_json, '$.version') DESC LIMIT 1),1), " +
        // why: removing and restoring a card bump its version too; that type is outside the version index, so it is read through the state index
        "COALESCE(json_extract(( " + Latest.Replace("$kind", "'board.card.archive.set'", StringComparison.Ordinal) + "), '$.version'), 1)) " +
        "AND NOT EXISTS(SELECT 1 FROM events INDEXED BY events_reply_card_state " +
        "WHERE type GLOB 'board.card.*' AND json_valid(payload_json) " +
        "AND type IN ('board.card.linked','board.card.pr.bound','board.card.link.conflicted') " +
        "AND json_extract(payload_json, '$.card')=$card AND seq > $resolved) " +
        "AND NOT COALESCE(( " + LatestHandsOff + "), 0) " +
        "AND NOT COALESCE(json_extract(( " + Latest.Replace("$kind", "'board.card.moved','board.card.reopened','board.card.archive.set'", StringComparison.Ordinal) + "), '$.archived'), 0) ";

    internal async ValueTask<Result<Unit>> Apply(SqliteUnitOfWork session, LedgerEntry entry, LedgerAppend append, CancellationToken cancellationToken)
    {
        if (append.AlreadyRecorded)
        {
            return await Replay(session, entry, cancellationToken).ConfigureAwait(false);
        }

        if (Destination is { } target)
        {
            var check = await Check(session, target, cancellationToken).ConfigureAwait(false);
            if (check.IsError)
            {
                return check.Error;
            }
        }

        var statement = new SqlStatement(Destination is null ? ReleaseSql : ClaimSql, c => c.Bind("$target", Request.Target)
            .Bind("$card", Request.Card.Value).Bind("$reply", Request.ReplyId.Value).Bind("$seq", Destination is null ? RequestSequence : append.Sequence));
        var changed = await SqliteQueries.Execute(session, statement, cancellationToken).ConfigureAwait(false);
        if (changed.IsError)
        {
            return LedgerDatabase.Translate(changed.Error);
        }

        return changed.Value == 1 ? Unit.Value : SindriErrors.InvalidInput.With(Destination is null ? "reply_not_active" : "target_busy");
    }

    private async ValueTask<Result<Unit>> Check(SqliteUnitOfWork session, ReplyDestination destination, CancellationToken cancellationToken)
    {
        var card = Request.Card.Value;
        var version = Request.ExpectedVersion;
        if (version < 1 || string.IsNullOrWhiteSpace(Request.Target) ||
            !string.Equals(Request.Target, destination.Canonical, StringComparison.Ordinal) ||
            !string.Equals(Request.ExpectedTarget, destination.Fingerprint, StringComparison.Ordinal))
        {
            return SindriErrors.InvalidInput.With("stale_target");
        }

        var added = $"{EventTypes.BoardCardAdded}:{card}";
        var statement = new SqlStatement(Acceptable, c => c.Bind("$card", card).Bind("$added", added)
            .Bind("$removed", $"{EventTypes.BoardCardRemoved}:{card}").Bind("$resolved", destination.ResolvedThrough)
            .Bind("$version", version));
        var allowed = await SqliteQueries.One(session, statement, (IRowMapper<int>)CountMapper.Instance, cancellationToken).ConfigureAwait(false);
        if (allowed.IsError)
        {
            return LedgerDatabase.Translate(allowed.Error);
        }

        return allowed.Value == 1 ? Unit.Value : SindriErrors.InvalidInput.With("stale_card");
    }

    private static async ValueTask<Result<Unit>> Replay(SqliteUnitOfWork session, LedgerEntry entry, CancellationToken cancellationToken)
    {
        var saved = await SqliteQueries.List(session, new SqlStatement(LedgerSql.SelectEventByKey, c => c.Bind("$key", entry.IdempotencyKey)),
            LedgerEventMapper.Instance, cancellationToken).ConfigureAwait(false);
        if (saved.IsError)
        {
            return LedgerDatabase.Translate(saved.Error);
        }

        var previous = saved.Value.Single().Envelope;
        return string.Equals(previous.Actor, entry.Envelope.Actor, StringComparison.Ordinal) && string.Equals(previous.Payload, entry.Envelope.Payload, StringComparison.Ordinal)
            ? Unit.Value : SindriErrors.InvalidInput.With("reply_conflict");
    }
}
