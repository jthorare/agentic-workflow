using Aw.Forge.Core.Pulls;
using Aw.Forge.Core.Refs;
using Aw.Kernel;

namespace Aw.Forge.Infrastructure.GitHub;

/// <summary>The commits of a branch and their checks, in one GraphQL query.</summary>
internal sealed partial class GitHubForge
{
    public ValueTask<Result<IReadOnlyList<CommitChecks>>> RecentChecks(ForgeRepo repo, string branch, CancellationToken cancellationToken) =>
        throw new NotSupportedException();
}
