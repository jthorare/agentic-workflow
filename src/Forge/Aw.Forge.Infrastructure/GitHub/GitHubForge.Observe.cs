using Aw.Forge.Core.Pulls;
using Aw.Forge.Core.Refs;
using Aw.Kernel;

namespace Aw.Forge.Infrastructure.GitHub;

internal sealed partial class GitHubForge
{
    public ValueTask<Result<PullObservation>> Observe(ForgeRef pull, CancellationToken cancellationToken) =>
        throw new NotSupportedException("red: strict observation");
}
