using Aw.Kernel;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.FixProofs;

/// <summary>Port: the checks and proofs of the cards, under Sindri's home. SND-PROOF-005 when it can't be read or written.</summary>
public interface IProofStore
{
    /// <summary>The card's check now.</summary>
    /// <param name="card">The card.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The check, or null when it has none.</returns>
    public ValueTask<Result<FrozenProofCheck?>> Check(BoardCardId card, CancellationToken cancellationToken);

    /// <summary>Makes a check the card's check.</summary>
    /// <param name="check">The check.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>Success.</returns>
    public ValueTask<Result<Unit>> Freeze(FrozenProofCheck check, CancellationToken cancellationToken);

    /// <summary>Notes that the card's check starts now, before any of its runs.</summary>
    /// <param name="card">The card.</param>
    /// <param name="at">Now.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>Success.</returns>
    public ValueTask<Result<Unit>> Begin(BoardCardId card, DateTimeOffset at, CancellationToken cancellationToken);

    /// <summary>The card's proofs and how often its check was started.</summary>
    /// <param name="card">The card.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The history, empty for a card without one.</returns>
    public ValueTask<Result<ProofHistory>> History(BoardCardId card, CancellationToken cancellationToken);

    /// <summary>Adds a proof; older ones stay as they are.</summary>
    /// <param name="proof">The proof.</param>
    /// <param name="pictures">A PNG for each side it names in <see cref="FixProof.Pictures"/>.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>Success.</returns>
    public ValueTask<Result<Unit>> Add(FixProof proof, IReadOnlyDictionary<ProofSide, ReadOnlyMemory<byte>> pictures, CancellationToken cancellationToken);

    /// <summary>Stages the proof, commits its ledger entry, then publishes the staged files.</summary>
    public ValueTask<Result<Unit>> Add(FixProof proof, IReadOnlyDictionary<ProofSide, ReadOnlyMemory<byte>> pictures,
        ProofCommit commit, CancellationToken cancellationToken);

    /// <summary>A picture of the card's newest proof.</summary>
    /// <param name="card">The card.</param>
    /// <param name="side">The commit.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The PNG, or null when there is none.</returns>
    public ValueTask<Result<ReadOnlyMemory<byte>?>> Picture(BoardCardId card, ProofSide side, CancellationToken cancellationToken);

    /// <summary>A picture of one screen of the card's newest proof.</summary>
    /// <param name="card">The card.</param>
    /// <param name="side">The commit.</param>
    /// <param name="key">The screen's name.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The PNG, or null when the proof has no such screen or picture.</returns>
    public ValueTask<Result<ReadOnlyMemory<byte>?>> Picture(BoardCardId card, ProofSide side, string key, CancellationToken cancellationToken);

    /// <summary>Where the evidence of the card's newest proof is. Nothing is opened.</summary>
    /// <param name="proof">The card's newest proof.</param>
    /// <returns>One entry for each reference its comparisons name.</returns>
    public IReadOnlyList<ProofEvidence> Evidence(FixProof proof);
}
