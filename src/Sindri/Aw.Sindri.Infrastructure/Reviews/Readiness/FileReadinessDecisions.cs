using Aw.Kernel;
using Aw.Sindri.Core.Control;
using Aw.Sindri.Core.Reviews.Readiness;

namespace Aw.Sindri.Infrastructure.Reviews.Readiness;

internal sealed class FileReadinessDecisions(ISindriHome home) : IReadinessDecisions
{
    public ValueTask<Result<bool>> Append(ReadinessDecision decision, CancellationToken cancellationToken) =>
        throw new NotSupportedException("red: " + home.Path);
}
