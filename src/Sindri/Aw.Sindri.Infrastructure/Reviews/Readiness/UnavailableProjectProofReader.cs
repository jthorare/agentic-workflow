using Aw.Kernel;
using Aw.Sindri.Core.Reviews.Readiness;

namespace Aw.Sindri.Infrastructure.Reviews.Readiness;

internal sealed class UnavailableProjectProofReader : IProjectProofReader
{
    public ValueTask<Result<ProjectProof>> Read(ProjectProofRequest request, CancellationToken cancellationToken) =>
        ValueTask.FromResult(Results.Failure<ProjectProof>(Core.SindriErrors.ReadyProofUnavailable.With("no project proof reader is registered yet (issue 5222, position 08)")));
}
