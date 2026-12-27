using Aw.Forge.Core.Pulls;
using Aw.Forge.Core.Refs;
using Aw.Kernel;

namespace Aw.Forge.Infrastructure.GitHub;

/// <summary>The commits of a branch and their checks, in one GraphQL query.</summary>
internal sealed partial class GitHubForge
{
    public async ValueTask<Result<IReadOnlyList<CommitChecks>>> RecentChecks(ForgeRepo repo, string branch, CancellationToken cancellationToken)
    {
        if (_api.Guard(repo.Host) is { } refused)
        {
            return refused;
        }

        var reply = await _api.Query(repo.Host, BranchHistory.Body(repo, branch), cancellationToken).ConfigureAwait(false);
        if (reply.IsError)
        {
            return reply.Error;
        }

        return reply.Value.Ok ? BranchHistory.Read(reply.Value.Body, branch) : GitHubApi.Fail(reply.Value);
    }
}
