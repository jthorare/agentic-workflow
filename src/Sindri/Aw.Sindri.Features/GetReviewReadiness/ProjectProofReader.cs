using Aw.Kernel;
using Aw.Sindri.Core.Reviews.Readiness;

namespace Aw.Sindri.Features.GetReviewReadiness;

/// <summary>
/// The project proof reader (issue 5222, position 08b): reads the frozen brief and the proof entries for one exact target
/// and joins them through <see cref="ProjectCoverage"/>. A source error passes through, so the readiness decision holds.
/// </summary>
internal sealed class ProjectProofReader(IProjectBriefSource briefs, IProjectProofSource proofs) : IProjectProofReader
{
    public async ValueTask<Result<ProjectProof>> Read(ProjectProofRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var brief = await briefs.Read(request, cancellationToken).ConfigureAwait(false);
        if (brief.IsError)
        {
            return brief.Error;
        }

        var entries = await proofs.Read(request, cancellationToken).ConfigureAwait(false);
        return entries.IsError ? entries.Error : ProjectCoverage.Compute(request, brief.Value, entries.Value);
    }
}
