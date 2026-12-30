using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Reviews.Readiness;

namespace Aw.Sindri.Testing.Readiness;

/// <summary>In-memory <see cref="IProjectBriefSource"/> fake sharing <see cref="ProjectBriefSourceContract"/> with the file adapter.</summary>
public sealed class FakeProjectBriefSource : IProjectBriefSource
{
    private readonly Dictionary<(long RepoId, int Number), ProjectBrief> _briefs = [];

    /// <summary>Stores a frozen brief for one pull request.</summary>
    /// <param name="repoId">Repository id.</param>
    /// <param name="number">Pull request number.</param>
    /// <param name="brief">Frozen brief.</param>
    public void Seed(long repoId, int number, ProjectBrief brief) => _briefs[(repoId, number)] = brief;

    /// <inheritdoc />
    public ValueTask<Result<ProjectBrief>> Read(ProjectProofRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return ValueTask.FromResult(_briefs.TryGetValue((request.RepoId, request.Number), out var brief)
            ? Results.Success(brief)
            : SindriErrors.ReadyProofUnavailable.With("no frozen brief for this pull request"));
    }
}
