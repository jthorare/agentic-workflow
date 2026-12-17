using Aw.Kernel;
using Aw.Sindri.Core.Control;
using Aw.Sindri.Core.Reviews.Readiness;

namespace Aw.Sindri.Infrastructure.Reviews.Readiness;

internal sealed class FileReadinessPolicySource(ISindriHome home) : IReadinessPolicySource
{
    public ValueTask<Result<ReadinessPolicy>> Read(CancellationToken cancellationToken) =>
        throw new NotSupportedException("red: " + home.Path);
}
