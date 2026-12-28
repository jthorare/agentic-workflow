using Aw.Forge.Core.Pulls;
using Aw.Forge.Core.Refs;
using Aw.Kernel;

namespace Aw.Forge.Infrastructure.GitHub;

internal sealed partial class GitHubForge
{
    public async ValueTask<Result<PullObservation>> Observe(ForgeRef pull, CancellationToken cancellationToken)
    {
        if (_api.Guard(pull.Host) is { } refused)
        {
            return refused;
        }

        return await new GitHubObservation(_api, pull, _clock, (sha, runs, token) => Current(_api, pull, sha, runs, token)).Run(cancellationToken).ConfigureAwait(false);
    }
}
