using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.FixProofs;
using Aw.Sindri.Core.Lease;
using Aw.Sindri.Core.Ledger;
using Microsoft.Extensions.Logging;

namespace Aw.Sindri.Features.Boards.FixProofs;

/// <summary>Serializes the file and the ledger event with moves, hands-off and other proofs on the same card.</summary>
internal sealed partial class ProofRecorder(IProofStore store, ICallerContextAccessor callers, ICardAutomationGate gate, ILedgerStore ledger, HeldLease held, EventFactory events, ILogger<ProofRecorder> logger)
{
    internal IProofStore Store { get; } = store;

    internal async ValueTask<Result<ProveFixResult>> Record(FixProof proof, IReadOnlyDictionary<ProofSide, ReadOnlyMemory<byte>> pictures, CancellationToken cancellationToken)
    {
        var result = await gate.Automated(proof.Card, (card, ct) => Write(card, proof, pictures, ct), cancellationToken).ConfigureAwait(false);
        if (result.IsError)
        {
            Rejected(logger, result.Error.Code);
        }

        return result;
    }

    private async ValueTask<Result<ProveFixResult>> Write(BoardCardRow card, FixProof proof, IReadOnlyDictionary<ProofSide, ReadOnlyMemory<byte>> pictures, CancellationToken cancellationToken)
    {
        if (held.Current is not { } grant)
        {
            return BoardBindings.NotRunning();
        }

        var digest = Digest(proof);
        if (string.IsNullOrEmpty(digest) || !ValidHead(proof.NewCommit))
        {
            return SindriErrors.ProofHeadMismatch.With("Invalid commit or digest (fix: re-run proof on live PR HEAD)");
        }

        var key = $"{EventTypes.BoardCardProofRecorded}:{proof.Card.Value}:{proof.NewCommit}:{digest}";
        var known = await ledger.ByKey(key, cancellationToken).ConfigureAwait(false);
        if (known.IsError)
        {
            return known.Error;
        }

        if (known.Value is not null)
        {
            var history = await Store.History(card.Id, cancellationToken).ConfigureAwait(false);
            if (history.IsError)
            {
                return history.Error;
            }

            if (Latest(history.Value, proof) is { } last)
            {
                return new ProveFixResult(last);
            }

            // A different verdict on a genuine rerun must supersede the old verdict in both stores.
            key += string.Create(System.Globalization.CultureInfo.InvariantCulture, $":rerun:{history.Value.Proofs.Count}");
        }

        var commit = new ProofCommit(key, (clean, ct) => Append(card, clean, (digest, key), grant, ct));
        var added = await Store.Add(proof, pictures, commit, cancellationToken).ConfigureAwait(false);
        return added.IsError ? added.Error : new ProveFixResult(proof);
    }

    private static string? Digest(FixProof proof) => proof.Kind == ProofKind.VerificationPack ? proof.PackDigest : proof.CheckHash;

    private static FixProof? Latest(ProofHistory history, FixProof proof) =>
        history.Newest is { } last && Same(last, proof) ? last : null;

    private static bool ValidHead(string head) => head.Length == 40 && head.All(char.IsAsciiHexDigit);

    private static bool Same(FixProof last, FixProof proof) =>
        last.Kind == proof.Kind && last.Verdict == proof.Verdict
        && string.Equals(last.NewCommit, proof.NewCommit, StringComparison.Ordinal)
        && string.Equals(last.CheckHash, proof.CheckHash, StringComparison.Ordinal)
        && string.Equals(last.PackDigest, proof.PackDigest, StringComparison.Ordinal);

    private static ProofOutcome? Primary(List<ProofOutcome> objective, IReadOnlyList<ProofOutcome> all) =>
        objective.Find(static o => o.Shape == ProofOutcomeShape.MetricDelta)
        ?? (objective.Count > 0 ? objective[0] : all.Count > 0 ? all[0] : null);

    private async ValueTask<Result<Unit>> Append(BoardCardRow card, FixProof proof, (string Digest, string Key) identity, LeaseGrant grant, CancellationToken cancellationToken)
    {
        var objective = proof.Outcomes.Where(static o => o.Kind == ProofOutcomeKind.Objective).ToList();
        var primary = Primary(objective, proof.Outcomes);
        var pending = NeedsApproval(proof);
        var payload = new BoardCardProofRecorded(card.Id, card.Board, proof.Kind, proof.NewCommit, identity.Digest, proof.Verdict,
            primary, proof.Outcomes.Count, objective.Count, proof.Pictures.Count > 0, primary?.EvidenceRef ?? "proofs.jsonl",
            proof.Provenance ?? "sindri:fix-check", pending,
            proof.SubjectiveApprovedBy, proof.SubjectiveApprovedAt, callers.Current?.Actor ?? events.Scope.Actor);
        var appended = await ledger.Append(events.Entry(EventTypes.BoardCardProofRecorded, payload, identity.Key), grant, cancellationToken).ConfigureAwait(false);
        return appended.IsError ? appended.Error : Unit.Value;
    }

    private static bool NeedsApproval(FixProof proof) =>
        (proof.PendingSubjectiveKind == ProofOutcomeKind.Subjective || proof.Outcomes.Any(static o => o.Kind == ProofOutcomeKind.Subjective))
        && (proof.SubjectiveApprovedBy is null || proof.SubjectiveApprovedAt is null);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Rejected card proof ({Code})")]
    private static partial void Rejected(ILogger logger, string code);
}
