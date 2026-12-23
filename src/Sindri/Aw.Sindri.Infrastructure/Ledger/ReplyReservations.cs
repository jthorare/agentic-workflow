using System.Security.Cryptography;
using System.Text;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Control;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Lease;
using Aw.Sindri.Core.Ledger;
using Aw.Sindri.Core.Text;

namespace Aw.Sindri.Infrastructure.Ledger;

/// <summary>One stable lock file per attempt. A dead writer releases the lock but leaves the reservation.</summary>
internal sealed class ReplyReservations(SqliteLedger ledger, EventFactory events, ISindriHome home, ITextScrubber scrubber)
{
    internal Result<Attempt> Open(BoardCardReplyRequested request)
    {
        var folder = Path.Combine(home.Path, "reply-locks");
        var key = $"{request.Card.Value}:{request.ReplyId.Value}";
        var path = Path.Combine(folder, Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(key))) + ".lock");
        try
        {
            OwnerOnly.EnsureDirectory(folder);
            var options = new FileStreamOptions { Mode = FileMode.OpenOrCreate, Access = FileAccess.ReadWrite, Share = FileShare.None };
            if (!OperatingSystem.IsWindows())
            {
                options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
            }

            return new Attempt(this, request, new FileStream(path, options));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return SindriErrors.InvalidInput.With("target_busy");
        }
    }

    private readonly SqliteLedger _ledger = ledger;
    private readonly EventFactory _events = events;
    private readonly ITextScrubber _scrubber = scrubber;

    internal sealed class Attempt(ReplyReservations owner, BoardCardReplyRequested request, FileStream held) : IDisposable
    {
        private long _sequence;
        private bool _winner;

        public void Dispose() => held.Dispose();

        internal async ValueTask<Result<LedgerAppend>> Claim(ReplyDestination target, LeaseGrant grant, CancellationToken cancellationToken)
        {
            ObjectDisposedException.ThrowIf(!held.CanWrite, this);
            var entry = owner._events.Entry(EventTypes.BoardCardReplyRequested, request, Key(EventTypes.BoardCardReplyRequested));
            var result = await owner._ledger.Append(entry, grant, new ReplyMutation(request, target, RequestSequence: 0), cancellationToken).ConfigureAwait(false);
            if (result.IsSuccess)
            {
                _sequence = result.Value.Sequence;
                _winner |= !result.Value.AlreadyRecorded;
            }

            return result;
        }

        internal ValueTask<Result<LedgerAppend>> Confirm(string text, bool unconfirmed, LeaseGrant grant, CancellationToken cancellationToken) =>
            Finish(EventTypes.BoardCardReplied, new BoardCardReplied(request.Card, request.ReplyId, request.Caller, request.Launch, request.Route,
                request.Target, _sequence, owner._scrubber.Scrub(text))
            {
                Unconfirmed = unconfirmed,
            }, grant, cancellationToken);

        internal ValueTask<Result<LedgerAppend>> Reject(string code, LeaseGrant grant, CancellationToken cancellationToken) =>
            Finish(EventTypes.BoardCardReplyRejected, new BoardCardReplyRejected(request.Card, request.ReplyId, request.Caller, request.Launch,
                request.Route, request.Target, _sequence, code), grant, cancellationToken);

        internal async ValueTask<Result<LedgerAppend>> Reconcile(ReplyInspection proof, LeaseGrant grant, CancellationToken cancellationToken)
        {
            ObjectDisposedException.ThrowIf(!held.CanWrite, this);
            if (_winner || string.IsNullOrEmpty(proof.By) || !proof.Inspected)
            {
                return SindriErrors.InvalidInput.With("inspection_required");
            }

            // Any caller can inspect another's attempt. Never claim a new request during recovery.
            var key = Key(EventTypes.BoardCardReplyRequested);
            var verified = await VerifyRequest(key, cancellationToken).ConfigureAwait(false);
            if (verified.IsError)
            {
                return verified.Error;
            }

            _sequence = verified.Value;
            var outcome = await Outcome(cancellationToken).ConfigureAwait(false);
            if (outcome.IsError)
            {
                return outcome.Error;
            }

            if (outcome.Value is { } terminal)
            {
                return string.Equals(terminal.Envelope.Type, EventTypes.BoardCardReplyReconciled, StringComparison.Ordinal)
                    ? new LedgerAppend(terminal.Sequence, AlreadyRecorded: true) : SindriErrors.InvalidInput.With("reply_not_active");
            }

            if (!await proof.SealAndDrain(key, _sequence, cancellationToken).ConfigureAwait(false))
            {
                return SindriErrors.InvalidInput.With("drain_unverified");
            }

            var released = new BoardCardReplyReconciled(request.Card, request.ReplyId, proof.By, request.Launch, request.Route, request.Target, _sequence);
            return await Finish(EventTypes.BoardCardReplyReconciled, released, grant, cancellationToken).ConfigureAwait(false);
        }

        private async ValueTask<Result<long>> VerifyRequest(string key, CancellationToken cancellationToken)
        {
            var recorded = await owner._ledger.ByKey(key, cancellationToken).ConfigureAwait(false);
            if (recorded.IsError || recorded.Value is not { } original)
            {
                return recorded.IsError ? recorded.Error : SindriErrors.InvalidInput.With("reply_not_active");
            }

            var saved = owner._events.Payload<BoardCardReplyRequested>(original);
            if (saved.IsError || saved.Value != request)
            {
                return SindriErrors.InvalidInput.With("reply_conflict");
            }

            return original.Sequence;
        }

        internal async ValueTask<Result<LedgerEvent?>> Outcome(CancellationToken cancellationToken)
        {
            ObjectDisposedException.ThrowIf(!held.CanWrite, this);
            if (_sequence == 0)
            {
                return SindriErrors.InvalidInput.With("reply_not_verified");
            }

            foreach (var type in new[] { EventTypes.BoardCardReplied, EventTypes.BoardCardReplyRejected, EventTypes.BoardCardReplyReconciled })
            {
                var saved = await owner._ledger.ByKey(Key(type), cancellationToken).ConfigureAwait(false);
                if (saved.IsError || saved.Value is not null)
                {
                    return saved;
                }
            }

            return Results.Success<LedgerEvent?>(default);
        }

        private ValueTask<Result<LedgerAppend>> Finish<T>(string type, T payload, LeaseGrant grant, CancellationToken cancellationToken)
        {
            ObjectDisposedException.ThrowIf(!held.CanWrite, this);
            if (_sequence == 0 || (!_winner && type != EventTypes.BoardCardReplyReconciled))
            {
                return ValueTask.FromResult<Result<LedgerAppend>>(SindriErrors.InvalidInput.With("reply_not_active"));
            }

            var entry = owner._events.Entry(type, payload, Key(type));
            return owner._ledger.Append(entry, grant, new ReplyMutation(request, Destination: null, _sequence), cancellationToken);
        }

        private string Key(string type) => $"{type}:{request.Card.Value}:{request.ReplyId.Value}";
    }
}
