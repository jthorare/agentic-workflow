using Aw.Forge.Core;
using Aw.Forge.Core.Pulls;
using Aw.Forge.Core.Refs;
using Aw.Kernel;

namespace Aw.Forge.Infrastructure.World;

/// <summary>The commits of a branch and their checks.</summary>
internal partial class WorldForge
{
    public ValueTask<Result<IReadOnlyList<CommitChecks>>> RecentChecks(ForgeRepo repo, string branch, CancellationToken cancellationToken) =>
        Done(Guard(repo.Host) ?? Count(() => store.Read(state => state.History.TryGetValue(Tip(repo.Key, branch), out var commits)
            ? Results.Success<IReadOnlyList<CommitChecks>>([.. commits.Take(ForgeLimits.RecentCommits)])
            : Results.Failure<IReadOnlyList<CommitChecks>>(ForgeErrors.NotFound.With($"no branch '{branch}' in {repo.Owner}/{repo.Name}")))));

    public Result<Unit> SeedHistory(SeedHistoryRequest request) =>
        Guard(request.Repo.Host) is { } refused
            ? refused
            : Count(() => store.Write(state =>
            {
                state.History[Tip(request.Repo.Key, request.Branch)] = [.. request.Commits];
                return Results.Ok();
            }));
}
