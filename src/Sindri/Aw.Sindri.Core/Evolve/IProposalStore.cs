using Aw.Kernel;

namespace Aw.Sindri.Core.Evolve;

/// <summary>The proposals (issue 3787, piece 3): typed records in the local ledger; nothing here edits the repo.</summary>
public interface IProposalStore
{
    /// <summary>Saves a proposal, or merges it into the open one with the same target and <see cref="ProposalTitles.Normalized"/> title.</summary>
    /// <param name="proposal">The proposal and its sources.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>Where it landed.</returns>
    public ValueTask<Result<ProposalSaved>> Save(ProposalToSave proposal, CancellationToken cancellationToken);

    /// <summary>Lists proposals, newest first.</summary>
    /// <param name="state">Only this state, or null for all.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The proposals.</returns>
    public ValueTask<Result<IReadOnlyList<StoredProposal>>> List(ProposalState? state, CancellationToken cancellationToken);

    /// <summary>Finds one proposal.</summary>
    /// <param name="id">Its id.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The proposal, or null when there is none.</returns>
    public ValueTask<Result<StoredProposal?>> Find(ProposalId id, CancellationToken cancellationToken);

    /// <summary>Marks a proposal rejected; the same target and title is never saved again.</summary>
    /// <param name="id">Its id.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>The proposal as rejected; SND-PROP-001 when there is none, SND-PROP-002 when it is published, merged or rejected already.</returns>
    public ValueTask<Result<StoredProposal>> Reject(ProposalId id, CancellationToken cancellationToken);

    /// <summary>
    /// Parks the live proposal with this target and <see cref="ProposalTitles.Normalized"/> title when new evidence contradicts it: held with its
    /// attempts used up, so the stage gate never picks it again (<see cref="ProposalStates.MaxAttempts"/>), and still rejectable by the owner.
    /// </summary>
    /// <param name="target">Its target.</param>
    /// <param name="title">Its title, in any case and punctuation.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>The proposal as held, or null when no proposed, staged or held one has that target and title.</returns>
    public ValueTask<Result<StoredProposal?>> Hold(string target, string title, CancellationToken cancellationToken);

    /// <summary>
    /// The owner puts a parked proposal back in the queue: held to proposed, attempts 0, no held-by, and the actor and time recorded.
    /// </summary>
    /// <param name="id">Its id.</param>
    /// <param name="actor">Who released it (the caller's actor, such as 'human:cli').</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>The proposal as proposed; SND-PROP-001 when there is none, SND-PROP-003 when it is not held.</returns>
    public ValueTask<Result<StoredProposal>> Release(ProposalId id, string actor, CancellationToken cancellationToken);

    /// <summary>
    /// Writes one gate run's outcome only if the row is still as the gate read it (same state, attempts and updated time), so a hold or a reject that landed in between wins.
    /// </summary>
    /// <param name="id">Its id.</param>
    /// <param name="readAs">The row as the gate read it; must be one <see cref="ProposalStates.CanStage"/> allows.</param>
    /// <param name="outcome">The state (staged or held) and attempts to write, from <see cref="ProposalStates.After"/>.</param>
    /// <param name="heldBy">The gate layer that held it, or null when it is staged.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>Applied with the new row, or not applied with the current row; SND-PROP-001 when the row is gone, SND-CLI-003 when <paramref name="readAs"/> or <paramref name="outcome"/> is not stageable.</returns>
    public ValueTask<Result<StageResult>> Stage(ProposalId id, StoredProposal readAs, StageOutcome outcome, LeakLayer? heldBy, CancellationToken cancellationToken);
}
