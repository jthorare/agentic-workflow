using Aw.Forge.Core.Pulls;
using Aw.Forge.Core.Refs;
using Aw.Kernel;

namespace Aw.Forge.Infrastructure.World;

/// <summary>The commits of a branch and their checks.</summary>
internal partial class WorldForge
{
    public ValueTask<Result<IReadOnlyList<CommitChecks>>> RecentChecks(ForgeRepo repo, string branch, CancellationToken cancellationToken) =>
        throw new NotSupportedException();

    public Result<Unit> SeedHistory(SeedHistoryRequest request) => throw new NotSupportedException();
}
