using Aw.Kernel;
using Aw.Kernel.Data;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Lease;
using Aw.Sindri.Core.Ledger;
using Aw.Sindri.Infrastructure.Ledger;
using Microsoft.Data.Sqlite;

namespace Aw.Sindri.Infrastructure.Workflow;

/// <summary>The <see cref="ICardReplyStore"/> over the reservations of migration 0029.</summary>
internal sealed class CardReplyStore(ReplyReservations reservations, SqliteLedger ledger, LedgerDatabase database, EventFactory events) : ICardReplyStore
{
    private const string PendingSql = "SELECT reply_id FROM reply_reservations WHERE card=$card ORDER BY request_seq LIMIT 1 ";

    public async ValueTask<Result<SavedCardReply?>> Find(BoardCardId card, BoardReplyId reply, CancellationToken cancellationToken)
    {
        var recorded = await ByKey(EventTypes.BoardCardReplyRequested, card, reply.Value, cancellationToken).ConfigureAwait(false);
        if (recorded.IsError || recorded.Value is null)
        {
            return recorded.IsError ? recorded.Error : Results.Success<SavedCardReply?>(value: null);
        }

        var request = events.Payload<BoardCardReplyRequested>(recorded.Value);
        if (request.IsError)
        {
            return request.Error;
        }

        foreach (var type in new[] { EventTypes.BoardCardReplied, EventTypes.BoardCardReplyRejected, EventTypes.BoardCardReplyReconciled })
        {
            var ended = await ByKey(type, card, reply.Value, cancellationToken).ConfigureAwait(false);
            if (ended.IsError)
            {
                return ended.Error;
            }

            if (ended.Value is { } terminal)
            {
                return Results.Success<SavedCardReply?>(Ended(request.Value, type, terminal));
            }
        }

        return Results.Success<SavedCardReply?>(new SavedCardReply(request.Value, Outcome: null, Code: null));
    }

    // the refusal's reason, or whether the reply was proven
    private SavedCardReply Ended(BoardCardReplyRequested request, string type, LedgerEvent terminal)
    {
        var code = string.Equals(type, EventTypes.BoardCardReplyRejected, StringComparison.Ordinal) && events.Payload<BoardCardReplyRejected>(terminal) is { IsSuccess: true } rejected
            ? rejected.Value.Code : null;
        var unconfirmed = string.Equals(type, EventTypes.BoardCardReplied, StringComparison.Ordinal) && events.Payload<BoardCardReplied>(terminal) is { IsSuccess: true, Value.Unconfirmed: true };
        return new SavedCardReply(request, type, code) { Unconfirmed = unconfirmed };
    }

    public async ValueTask<Result<BoardCardReplyRequested?>> Pending(BoardCardId card, CancellationToken cancellationToken)
    {
        var held = await RecipeSessions.Read(database, [], (session, ct) =>
            RecipeSessions.List(session, new SqlStatement(PendingSql, c => c.Bind("$card", card.Value)), ReplyIdMapper.Instance, ct), cancellationToken).ConfigureAwait(false);
        if (held.IsError)
        {
            return held.Error;
        }

        if (held.Value.Count == 0 || !BoardReplyId.TryFrom(held.Value[0], out var reply))
        {
            return Results.Success<BoardCardReplyRequested?>(value: null);
        }

        var saved = await Find(card, reply, cancellationToken).ConfigureAwait(false);
        return saved.IsError ? saved.Error : Results.Success(saved.Value?.Request);
    }

    public Result<ICardReplyAttempt> Open(BoardCardReplyRequested request) =>
        reservations.Open(request).Map<ICardReplyAttempt>(static held => new Attempt(held));   // the caller disposes the attempt

    private ValueTask<Result<LedgerEvent?>> ByKey(string type, BoardCardId card, string reply, CancellationToken cancellationToken) =>
        ledger.ByKey($"{type}:{card.Value}:{reply}", cancellationToken);

    private sealed class Attempt(ReplyReservations.Attempt held) : ICardReplyAttempt
    {
        public ValueTask<Result<LedgerAppend>> Claim(string canonical, string fingerprint, long resolvedThrough, LeaseGrant grant, CancellationToken cancellationToken) =>
            held.Claim(new ReplyDestination(canonical, fingerprint, resolvedThrough), grant, cancellationToken);

        public ValueTask<Result<LedgerAppend>> Confirm(string text, bool unconfirmed, LeaseGrant grant, CancellationToken cancellationToken) =>
            held.Confirm(text, unconfirmed, grant, cancellationToken);

        public ValueTask<Result<LedgerAppend>> Reject(string code, LeaseGrant grant, CancellationToken cancellationToken) => held.Reject(code, grant, cancellationToken);

        // why: both transports are synchronous under the attempt lock, so holding the lock proves no sender of this attempt is left
        public ValueTask<Result<LedgerAppend>> Release(string by, LeaseGrant grant, CancellationToken cancellationToken) =>
            held.Reconcile(new ReplyInspection(by, Inspected: true, static (_, _, _) => ValueTask.FromResult(true)), grant, cancellationToken);

        public void Dispose() => held.Dispose();
    }

    private sealed class ReplyIdMapper : IRowMapper<string>
    {
        internal static readonly ReplyIdMapper Instance = new();

        public string Map(SqliteDataReader reader) => reader.GetString(0);
    }
}
