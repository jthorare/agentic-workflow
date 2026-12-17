using Aw.Kernel;
using Aw.Sindri.Core.Reviews.Readiness;

namespace Aw.Sindri.Infrastructure.Reviews.Readiness;

internal sealed class UnavailableProjectProofReader : IProjectProofReader
{
    public ValueTask<Result<ProjectProof>> Read(ProjectProofRequest request, CancellationToken cancellationToken) =>
        throw new NotSupportedException("red: proof stub");
}
