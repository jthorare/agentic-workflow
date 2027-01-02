using System.Globalization;
using Aw.Kernel;
using Aw.Kernel.Registration;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Scheduling;
using Aw.Sindri.Core.Worktrees;
using Microsoft.Extensions.Logging;

namespace Aw.Sindri.Features.Boards;

/// <summary>
/// One pass of the 'worktree-collision-radar' service (#5511 PR 4): <see cref="WorktreeScanner"/> refreshes what each active worktree changed, then this class records 'collision.detected' for every pair of one repo
/// that overlaps (<see cref="WorktreeCollisionRules"/>). No model and no ledger read; <c language="text">GET /sindri/status</c> is untouched. A repo whose files can't be listed keeps its last Terraform roots and never blocks.
/// </summary>
/// <param name="scanner">Refreshes the cache.</param>
/// <param name="tracked">Reads a repo's tracked files, for its Terraform roots.</param>
/// <param name="repos">The 'owner/name' of a checkout.</param>
/// <param name="cache">What the last passes read.</param>
/// <param name="events">Writes the events.</param>
/// <param name="log">Where a repo that can't be listed is named.</param>
[AwService(AwServiceLifetime.Scoped)]
internal sealed partial class WorktreeCollisionRadar(WorktreeScanner scanner, ITrackedFiles tracked, BoardRepos repos, WorktreeChangeCache cache, WorktreeEvents events, ILogger<WorktreeCollisionRadar> log)
{
    /// <summary>Runs one pass.</summary>
    /// <param name="run">The service's run.</param>
    /// <param name="cancellationToken">Cancels the reads and the appends.</param>
    /// <returns>What was found, or the first append error.</returns>
    public async ValueTask<Result<ScheduledResult>> Run(ScheduledRun run, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(run);
        var active = await scanner.Refresh(run.Slot, cancellationToken).ConfigureAwait(false);
        var (found, fresh) = (0, 0);
        Error? failed = null;
        foreach (var repo in active.GroupBy(static w => w.RepoRoot, StringComparer.Ordinal).OrderBy(static g => g.Key, StringComparer.Ordinal))
        {
            var scans = cache.Of(repo.Key).Where(static s => s.Files is { Count: > 0 }).ToList();
            if (scans.Count < 2)
            {
                continue;   // why: a pair needs two trees with changes; skip the 'git ls-files' too
            }

            await ReadRoots(repo.Key, cancellationToken).ConfigureAwait(false);
            var name = await repos.Of(repo.Key, cancellationToken).ConfigureAwait(false) ?? repo.First().Repo;
            foreach (var collision in WorktreeCollisionRules.Detect(WorktreeChangeCache.SetsOf(scans), cache.RootsOf(repo.Key)))
            {
                found++;
                var recorded = await Record(name, collision, run, cancellationToken).ConfigureAwait(false);
                failed ??= recorded.IsError ? recorded.Error : null;
                fresh += recorded is { IsSuccess: true, Value: true } ? 1 : 0;
            }
        }

        return failed is { } error
            ? error
            : fresh == 0 ? ScheduledResult.Quiet : new ScheduledResult(Idle: false, string.Create(CultureInfo.InvariantCulture, $"ok: {fresh} new collision(s) of {found} found"));
    }

    private async ValueTask<Result<bool>> Record(string repo, WorktreeCollision collision, ScheduledRun run, CancellationToken cancellationToken)
    {
        // why: the ids came from the registry and passed WorktreeId.TryFrom when the cache took them; a bad one is skipped, not recorded
        if (!WorktreeId.TryFrom(collision.First, out var first) || !WorktreeId.TryFrom(collision.Second, out var second))
        {
            return false;
        }

        return await events.Collided(new WorktreeCollisionDetected(repo, first, second, collision.Files, collision.TerraformRoot, collision.Severity), run.Grant, cancellationToken).ConfigureAwait(false);
    }

    private async ValueTask ReadRoots(string repoRoot, CancellationToken cancellationToken)
    {
        var paths = await tracked.Paths(repoRoot, cancellationToken).ConfigureAwait(false);
        if (paths.IsError)
        {
            NoRoots(log, repoRoot, paths.Error.Message);
            return;
        }

        cache.SetRoots(repoRoot, WorktreeCollisionRules.RootsOf(paths.Value));
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "worktree-collision-radar kept the old Terraform roots of {Repo}: {Reason}")]
    private static partial void NoRoots(ILogger log, string repo, string reason);
}
