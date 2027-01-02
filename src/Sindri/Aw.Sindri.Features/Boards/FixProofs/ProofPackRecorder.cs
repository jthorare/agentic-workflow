using Aw.Kernel;
using Aw.Sindri.Core.FixProofs;

namespace Aw.Sindri.Features.Boards.FixProofs;

/// <summary>Turns a pack of outcomes into the card's newest proof: it signs and keeps the pack, then writes the proof to the store and the ledger together.</summary>
/// <param name="packs">Signs and keeps the pack.</param>
/// <param name="recorder">Writes the proof.</param>
/// <param name="clock">The clock.</param>
internal sealed class ProofPackRecorder(IProofPacks packs, ProofRecorder recorder, TimeProvider clock)
{
    private static readonly Dictionary<ProofSide, ReadOnlyMemory<byte>> _none = [];

    /// <summary>Records a pack that was read already.</summary>
    /// <param name="target">The card and the commit.</param>
    /// <param name="pack">The pack's bytes.</param>
    /// <param name="content">What the pack says.</param>
    /// <param name="source">Who collected it, and its pictures.</param>
    /// <param name="cancellationToken">Cancels the writes.</param>
    /// <returns>The proof.</returns>
    internal async ValueTask<Result<ProveFixResult>> Record(
        ProofTarget target, ReadOnlyMemory<byte> pack, ProofPackContent content, ProofPackSource source, CancellationToken cancellationToken)
    {
        var digest = await packs.Stage(target.Card.Id, target.Head, source.Run, pack, cancellationToken).ConfigureAwait(false);
        if (digest.IsError)
        {
            return digest.Error;
        }

        var pictures = source.Pictures ?? _none;
        var proof = new FixProof(
            target.Card.Id, digest.Value, target.Head, target.Head, clock.GetUtcNow(),
            ProofVerdict.Fixed, source.Reason, [], [.. pictures.Keys.Order()])
        {
            Kind = ProofKind.VerificationPack,
            PackDigest = digest.Value,
            Provenance = ProofSources.Prefix + source.Run,
            Outcomes = content.Outcomes,
            PendingSubjectiveKind = content.NeedsSubjective ? ProofOutcomeKind.Subjective : null,
        };
        return await recorder.Record(proof, pictures, cancellationToken).ConfigureAwait(false);
    }
}
