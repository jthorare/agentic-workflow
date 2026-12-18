using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Evolve;

namespace Aw.Sindri.Testing;

/// <summary>The proposals in memory: save and merge by target and title, reject, hold, release and the conditional stage write. Kept honest by <see cref="ProposalStoreContract"/>.</summary>
/// <param name="clock">Stamps the rows.</param>
public sealed class FakeProposalStore(TimeProvider clock) : IProposalStore
{
    private const int ParkedAttempts = 3;

    private readonly List<StoredProposal> _rows = [];
    private int _next;

    /// <inheritdoc/>
    public ValueTask<Result<ProposalSaved>> Save(ProposalToSave proposal, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(proposal);
        var title = ProposalTitles.Normalized(proposal.Original.Title);
        var same = _rows.Where(p => p.Original.Target == proposal.Original.Target && ProposalTitles.Normalized(p.Original.Title) == title).ToList();
        if (same.FirstOrDefault(static p => p.State is not (ProposalState.Merged or ProposalState.Rejected)) is { } open)
        {
            var now = clock.GetUtcNow();
            Replace(open with { UpdatedAt = now });
            return Done(new ProposalSaved(open.Id, ProposalSaveOutcome.Merged));
        }

        if (same.FirstOrDefault(static p => p.State == ProposalState.Rejected) is { } rejected)
        {
            return Done(new ProposalSaved(rejected.Id, ProposalSaveOutcome.PreviouslyRejected));
        }

        var at = clock.GetUtcNow();
        var id = ProposalId.From("prp_" + (++_next).ToString("x32", System.Globalization.CultureInfo.InvariantCulture));
        _rows.Add(new StoredProposal(id, proposal.Original, ProposalState.Proposed, proposal.Tier, 0, HeldBy: null, [.. proposal.Sources.Select(static s => s.Session)], proposal.Origin, at, at, proposal.Draft));
        return Done(new ProposalSaved(id, ProposalSaveOutcome.Saved));
    }

    /// <inheritdoc/>
    public ValueTask<Result<IReadOnlyList<StoredProposal>>> List(ProposalState? state, CancellationToken cancellationToken) =>
        Done<IReadOnlyList<StoredProposal>>([.. _rows.Where(p => state is null || p.State == state).OrderByDescending(static p => p.UpdatedAt).ThenByDescending(static p => p.Id.Value, StringComparer.Ordinal)]);

    /// <inheritdoc/>
    public ValueTask<Result<StoredProposal?>> Find(ProposalId id, CancellationToken cancellationToken) => Done<StoredProposal?>(_rows.Find(p => p.Id == id));

    /// <inheritdoc/>
    public ValueTask<Result<StoredProposal>> Reject(ProposalId id, CancellationToken cancellationToken)
    {
        if (_rows.Find(p => p.Id == id) is not { } row)
        {
            return Failed<StoredProposal>(SindriErrors.ProposalNotFound.With(id.Value));
        }

        if (!row.Rejectable)
        {
            return Failed<StoredProposal>(SindriErrors.ProposalNotRejectable.With($"{id.Value} is {row.State}"));
        }

        var rejected = row with { State = ProposalState.Rejected, UpdatedAt = clock.GetUtcNow() };
        Replace(rejected);
        return Done(rejected);
    }

    /// <inheritdoc/>
    public ValueTask<Result<StoredProposal?>> Hold(string target, string title, CancellationToken cancellationToken)
    {
        var norm = ProposalTitles.Normalized(title);
        var live = _rows.Find(p => p.Original.Target == target && ProposalTitles.Normalized(p.Original.Title) == norm
            && p.State is ProposalState.Proposed or ProposalState.Staged or ProposalState.Held);
        if (live is null)
        {
            return Done<StoredProposal?>(value: null);
        }

        var held = live with { State = ProposalState.Held, Attempts = ParkedAttempts, HeldBy = null, UpdatedAt = clock.GetUtcNow() };
        Replace(held);
        return Done<StoredProposal?>(held);
    }

    /// <inheritdoc/>
    public ValueTask<Result<StoredProposal>> Release(ProposalId id, string actor, CancellationToken cancellationToken)
    {
        if (_rows.Find(p => p.Id == id) is not { } row)
        {
            return Failed<StoredProposal>(SindriErrors.ProposalNotFound.With(id.Value));
        }

        if (row.State != ProposalState.Held)
        {
            return Failed<StoredProposal>(SindriErrors.ProposalNotReleasable.With($"{id.Value} is {row.State}"));
        }

        var now = clock.GetUtcNow();
        var released = row with { State = ProposalState.Proposed, Attempts = 0, HeldBy = null, ReleasedBy = actor, ReleasedAt = now, UpdatedAt = now };
        Replace(released);
        return Done(released);
    }

    /// <inheritdoc/>
    public ValueTask<Result<StageResult>> Stage(ProposalId id, StoredProposal readAs, StageOutcome outcome, LeakLayer? heldBy, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(readAs);
        ArgumentNullException.ThrowIfNull(outcome);
        if (!ProposalStates.CanStage(readAs.State, readAs.Attempts) || outcome.State is not (ProposalState.Staged or ProposalState.Held))
        {
            return Failed<StageResult>(SindriErrors.InvalidInput.With($"proposal {id.Value} can't be staged"));
        }

        if (_rows.Find(p => p.Id == id) is not { } row)
        {
            return Failed<StageResult>(SindriErrors.ProposalNotFound.With(id.Value));
        }

        if (row.State != readAs.State || row.Attempts != readAs.Attempts || row.UpdatedAt != readAs.UpdatedAt)
        {
            return Done(new StageResult(Applied: false, row));
        }

        var staged = row with { State = outcome.State, Attempts = outcome.Attempts, HeldBy = heldBy, UpdatedAt = clock.GetUtcNow() };
        Replace(staged);
        return Done(new StageResult(Applied: true, staged));
    }

    private static ValueTask<Result<T>> Done<T>(T value) => ValueTask.FromResult<Result<T>>(value);

    private static ValueTask<Result<T>> Failed<T>(Error error) => ValueTask.FromResult<Result<T>>(error);

    private void Replace(StoredProposal row) => _rows[_rows.FindIndex(p => p.Id == row.Id)] = row;
}
