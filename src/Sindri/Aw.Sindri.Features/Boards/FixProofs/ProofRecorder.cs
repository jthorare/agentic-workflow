using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.FixProofs;
using Aw.Sindri.Core.Lease;
using Aw.Sindri.Core.Ledger;
using Microsoft.Extensions.Logging;

namespace Aw.Sindri.Features.Boards.FixProofs;

/// <summary>Serializes the file and the ledger event with moves, hands-off and other proofs on the same card.</summary>
internal sealed partial class ProofRecorder(IProofStore store, ICallerContextAccessor callers, ICardAutomationGate gate,
    IBoardLedger ledger, HeldLease held, EventFactory events, ILogger<ProofRecorder> logger)
{
    internal IProofStore Store { get; } = store;

    internal ValueTask<Result<ProveFixResult>> Record(FixProof proof,
        IReadOnlyDictionary<ProofSide, ReadOnlyMemory<byte>> pictures, CancellationToken cancellationToken) =>
        Record(proof, pictures, visuals: null, cancellationToken);

    /// <summary>Records a proof with the pictures of its screens.</summary>
    /// <param name="proof">The proof.</param>
    /// <param name="pictures">The before and after pictures.</param>
    /// <param name="visuals">The pictures of single screens, or null.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>The proof, or why it was not kept.</returns>
    internal async ValueTask<Result<ProveFixResult>> Record(FixProof proof, IReadOnlyDictionary<ProofSide, ReadOnlyMemory<byte>> pictures,
        IReadOnlyDictionary<(ProofSide Side, string Key), ReadOnlyMemory<byte>>? visuals, CancellationToken cancellationToken)
    {
        var result = await gate.Automated(proof.Card, (card, ct) => Write(card, proof, (pictures, visuals), ct), cancellationToken).ConfigureAwait(false);
        if (result.IsError)
        {
            Rejected(logger, result.Error.Code);
        }

        return result;
    }

    private async ValueTask<Result<ProveFixResult>> Write(BoardCardRow card, FixProof proof,
        (IReadOnlyDictionary<ProofSide, ReadOnlyMemory<byte>> Sides,
            IReadOnlyDictionary<(ProofSide Side, string Key), ReadOnlyMemory<byte>>? Visuals) pictures,
        CancellationToken cancellationToken)
    {
        if (held.Current is not { } grant)
        {
            return BoardBindings.NotRunning();
        }

        var digest = proof.Digest();
        if (string.IsNullOrEmpty(digest) || !FixProof.IsCommit(proof.NewCommit))
        {
            return SindriErrors.ProofHeadMismatch.With("Invalid commit or digest (fix: re-run proof on live PR HEAD)");
        }

        var key = $"{EventTypes.BoardCardProofRecorded}:{proof.Card.Value}:{proof.NewCommit}:{digest}";
        var known = await ledger.ByKey(key, cancellationToken).ConfigureAwait(false);
        if (known.IsError)
        {
            return known.Error;
        }

        FixProof? previous = null;
        if (known.Value is not null)
        {
            var rerun = await Rerun(card, proof, cancellationToken).ConfigureAwait(false);
            if (rerun.IsError)
            {
                return rerun.Error;
            }

            previous = rerun.Value.Previous;
            key += rerun.Value.Suffix;
        }

        var commit = new ProofCommit(key, (clean, ct) => Append(card, clean, (digest, key), grant, ct))
        {
            Reuse = previous is not null,
            Visuals = pictures.Visuals,
        };
        var added = await Store.Add(proof, pictures.Sides, commit, cancellationToken).ConfigureAwait(false);
        return added.IsError ? added.Error : new ProveFixResult(previous ?? proof);
    }

    private async ValueTask<Result<(string Suffix, FixProof? Previous)>> Rerun(BoardCardRow card, FixProof proof, CancellationToken cancellationToken)
    {
        var history = await Store.History(card.Id, cancellationToken).ConfigureAwait(false);
        if (history.IsError)
        {
            return history.Error;
        }

        if (history.Value.Newest is { } last && Same(last, proof) && card.ProofSummary?.Matches(proof) == true)
        {
            return (string.Empty, last);
        }

        // The file may have been restored from an older backup. Only the ledger knows which keys it used.
        var head = await ledger.Head(cancellationToken).ConfigureAwait(false);
        return head.IsError ? head.Error : (string.Create(System.Globalization.CultureInfo.InvariantCulture, $":rerun:{head.Value}"), null);
    }

    private static bool Same(FixProof last, FixProof proof) =>
        last.Kind == proof.Kind && last.Verdict == proof.Verdict
        // why: the same output may now need a person's look, or come from the board's command and not from the owner's own pack
        && last.PendingSubjectiveKind == proof.PendingSubjectiveKind && ProofSources.IsBoardRun(last.Provenance) == ProofSources.IsBoardRun(proof.Provenance)
        // why: the same report may come with another picture, and a person accepts the picture
        && Pictures(last).SequenceEqual(Pictures(proof), StringComparer.Ordinal)
        && string.Equals(last.NewCommit, proof.NewCommit, StringComparison.Ordinal)
        && string.Equals(last.OldCommit, proof.OldCommit, StringComparison.Ordinal)
        && string.Equals(last.OldNamedBy, proof.OldNamedBy, StringComparison.Ordinal)
        && string.Equals(last.Digest(), proof.Digest(), StringComparison.Ordinal);

    private static IEnumerable<string?> Pictures(FixProof proof) => (proof.VisualBaselines ?? []).Select(static v => v.AfterSha256);

    private static ProofOutcome? Primary(List<ProofOutcome> objective, IReadOnlyList<ProofOutcome> all) =>
        objective.Find(static o => o.Shape == ProofOutcomeShape.MetricDelta)
        ?? (objective.Count > 0 ? objective[0] : all.Count > 0 ? all[0] : null);

    private async ValueTask<Result<Unit>> Append(BoardCardRow card, FixProof proof, (string Digest, string Key) identity,
        LeaseGrant grant, CancellationToken cancellationToken)
    {
        var objective = proof.Outcomes.Where(static o => o.Kind == ProofOutcomeKind.Objective).ToList();
        var primary = Primary(objective, proof.Outcomes);
        var pending = NeedsApproval(proof);
        var payload = new BoardCardProofRecorded(card.Id, card.Board, proof.Kind, proof.NewCommit, identity.Digest, proof.Verdict,
            primary, proof.Outcomes.Count, objective.Count, proof.Pictures.Count > 0, primary?.EvidenceRef ?? "proofs.jsonl",
            proof.Provenance ?? "sindri:fix-check", pending,
            proof.SubjectiveApprovedBy, proof.SubjectiveApprovedAt, callers.Current?.Actor ?? events.Scope.Actor)
        {
            VisualBaselines = proof.VisualBaselines,
        };
        var appended = await ledger.Append(events.Entry(EventTypes.BoardCardProofRecorded, payload, identity.Key),
            grant, cancellationToken).ConfigureAwait(false);
        return appended.IsError ? appended.Error
            : appended.Value.AlreadyRecorded ? SindriErrors.ProofStoreUnusable.With("The proof key already belongs to another event")
            : Unit.Value;
    }

    private static bool NeedsApproval(FixProof proof) =>
        (proof.PendingSubjectiveKind == ProofOutcomeKind.Subjective || proof.Outcomes.Any(static o => o.Kind == ProofOutcomeKind.Subjective))
        && (proof.SubjectiveApprovedBy is null || proof.SubjectiveApprovedAt is null);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Rejected card proof ({Code})")]
    private static partial void Rejected(ILogger logger, string code);
}
