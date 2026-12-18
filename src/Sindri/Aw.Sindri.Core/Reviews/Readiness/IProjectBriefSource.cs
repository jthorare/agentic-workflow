using Aw.Kernel;

namespace Aw.Sindri.Core.Reviews.Readiness;

/// <summary>Reads the frozen brief for a pull request's project.</summary>
public interface IProjectBriefSource
{
    /// <summary>Reads the brief.</summary>
    /// <param name="request">The exact target.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The brief, or an error when no frozen brief exists or it can't be read.</returns>
    public ValueTask<Result<ProjectBrief>> Read(ProjectProofRequest request, CancellationToken cancellationToken);
}
