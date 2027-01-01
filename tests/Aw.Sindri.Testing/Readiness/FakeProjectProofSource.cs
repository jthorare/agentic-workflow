using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Reviews.Readiness;

namespace Aw.Sindri.Testing.Readiness;

/// <summary>In-memory <see cref="IProjectProofSource"/> fake sharing <see cref="ProjectProofSourceContract"/> with the file adapter.</summary>
public sealed class FakeProjectProofSource : IProjectProofSource
{
    private readonly Dictionary<(long RepoId, int Number), IReadOnlyList<ProofEntry>> _proofs = [];

    /// <summary>Stores proof entries for one pull request.</summary>
    /// <param name="repoId">Repository id.</param>
    /// <param name="number">Pull request number.</param>
    /// <param name="entries">Proof entries.</param>
    public void Seed(long repoId, int number, IReadOnlyList<ProofEntry> entries) => _proofs[(repoId, number)] = entries;

    /// <inheritdoc />
    public ValueTask<Result<IReadOnlyList<ProofEntry>>> Read(ProjectProofRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return ValueTask.FromResult(_proofs.TryGetValue((request.RepoId, request.Number), out var entries)
            ? Results.Success(entries)
            : SindriErrors.ReadyProofUnavailable.With("no project proof for this pull request"));
    }
}
