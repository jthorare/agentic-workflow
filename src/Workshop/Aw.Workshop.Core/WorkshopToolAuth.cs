using Aw.Kernel;

namespace Aw.Workshop.Core;

/// <summary>
/// Enforces Workshop agent tool authorization: default-off 'workshop_agent_read' opt-in (defaults to <see langword="false"/>,
/// refusing reads with 'SND-WORKSHOP-018'), board-to-repo scope isolation ('SND-WORKSHOP-019'), durable 'op_id'
/// reconciliation, and zero auto-merge paths.
/// </summary>
/// <param name="store">Workshop tool state store.</param>
/// <param name="clock">Clock used to timestamp queued operations.</param>
public sealed partial class WorkshopToolAuth(IWorkshopToolStore store, TimeProvider clock)
{
    /// <summary>Default maximum evidence items returned when 'limit' is omitted.</summary>
    public const int DefaultEvidenceLimit = 20;

    /// <summary>Hard upper cap on evidence items returned by one call.</summary>
    public const int MaxEvidenceLimit = 50;

    /// <summary>Default value of 'workshop_agent_read' for every repository until explicitly opted in.</summary>
    public const bool DefaultAgentReadEnabled = false;

    /// <summary>Authorizes and serves 'workshop_map'.</summary>
    /// <param name="caller">Authenticated caller scope.</param>
    /// <param name="boardKey">Optional board override.</param>
    /// <param name="routeFilter">Optional route substring filter.</param>
    /// <param name="snapshotFilter">Optional snapshot name filter.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The filtered World Graph map or an SND-WORKSHOP-* refusal.</returns>
    public async ValueTask<Result<WorkshopMapSnapshot>> ReadMap(
        WorkshopCallerScope caller,
        string? boardKey,
        string? routeFilter,
        string? snapshotFilter,
        CancellationToken cancellationToken)
    {
        var scope = await ResolveAuthorizedScopeAsync(caller, boardKey, cancellationToken).ConfigureAwait(false);
        if (scope.IsError)
        {
            return scope.Error;
        }

        if (await RequireAgentReadAsync(scope.Value.RepoKey, cancellationToken).ConfigureAwait(false) is { } denied)
        {
            return denied;
        }

        var mapResult = await store.GetMap(scope.Value.BoardKey, scope.Value.RepoKey, cancellationToken).ConfigureAwait(false);
        if (mapResult.IsError)
        {
            return mapResult.Error;
        }

        var map = mapResult.Value;
        var routes = string.IsNullOrWhiteSpace(routeFilter)
            ? map.Routes
            : [.. map.Routes.Where(r => r.Contains(routeFilter, StringComparison.OrdinalIgnoreCase))];
        var snapshots = string.IsNullOrWhiteSpace(snapshotFilter)
            ? map.Snapshots
            : [.. map.Snapshots.Where(s => string.Equals(s, snapshotFilter, StringComparison.Ordinal))];
        return map with { Routes = routes, Snapshots = snapshots };
    }

    /// <summary>Authorizes and serves 'workshop_evidence'.</summary>
    /// <param name="caller">Authenticated caller scope.</param>
    /// <param name="query">Evidence query parameters.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>Scrubbed evidence items or an SND-WORKSHOP-* refusal.</returns>
    public async ValueTask<Result<WorkshopEvidenceResult>> ReadEvidence(
        WorkshopCallerScope caller,
        WorkshopEvidenceQuery query,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var scope = await ResolveAuthorizedScopeAsync(caller, query.BoardKey, cancellationToken).ConfigureAwait(false);
        if (scope.IsError)
        {
            return scope.Error;
        }

        if (!string.IsNullOrWhiteSpace(query.EvidenceKey))
        {
            return await ReadSingleEvidenceAsync(caller, scope.Value, query.EvidenceKey, cancellationToken).ConfigureAwait(false);
        }

        if (await RequireAgentReadAsync(scope.Value.RepoKey, cancellationToken).ConfigureAwait(false) is { } denied)
        {
            return denied;
        }

        var cap = Math.Clamp(query.Limit ?? DefaultEvidenceLimit, 1, MaxEvidenceLimit);
        var listed = await store.ListEvidence(scope.Value.BoardKey, cancellationToken).ConfigureAwait(false);
        if (listed.IsError)
        {
            return listed.Error;
        }

        var filtered = listed.Value
            .Where(e => RepoMatchesCaller(caller, e.RepoKey) && (string.IsNullOrWhiteSpace(query.TraceKey) || string.Equals(e.TraceKey, query.TraceKey, StringComparison.Ordinal)))
            .Take(cap)
            .ToArray();
        return new WorkshopEvidenceResult(scope.Value.BoardKey, scope.Value.RepoKey, filtered);
    }

    /// <summary>Authorizes and serves 'workshop_capsule'.</summary>
    /// <param name="caller">Authenticated caller scope.</param>
    /// <param name="boardKey">Optional board override.</param>
    /// <param name="capsuleKey">Optional capsule key.</param>
    /// <param name="missionFilter">Optional mission key filter.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>Matching capsules or an SND-WORKSHOP-* refusal.</returns>
    public async ValueTask<Result<WorkshopCapsuleResult>> ReadCapsule(
        WorkshopCallerScope caller,
        string? boardKey,
        string? capsuleKey,
        string? missionFilter,
        CancellationToken cancellationToken)
    {
        var scope = await ResolveAuthorizedScopeAsync(caller, boardKey, cancellationToken).ConfigureAwait(false);
        if (scope.IsError)
        {
            return scope.Error;
        }

        if (!string.IsNullOrWhiteSpace(capsuleKey))
        {
            return await ReadSingleCapsuleAsync(caller, scope.Value, capsuleKey, cancellationToken).ConfigureAwait(false);
        }

        if (await RequireAgentReadAsync(scope.Value.RepoKey, cancellationToken).ConfigureAwait(false) is { } denied)
        {
            return denied;
        }

        var listed = await store.ListCapsules(scope.Value.BoardKey, cancellationToken).ConfigureAwait(false);
        if (listed.IsError)
        {
            return listed.Error;
        }

        var filtered = listed.Value
            .Where(c => RepoMatchesCaller(caller, c.RepoKey) && (string.IsNullOrWhiteSpace(missionFilter) || string.Equals(c.MissionKey, missionFilter, StringComparison.OrdinalIgnoreCase)))
            .ToArray();
        return new WorkshopCapsuleResult(scope.Value.BoardKey, scope.Value.RepoKey, filtered);
    }

    /// <summary>Authorizes and serves 'workshop_compare'.</summary>
    /// <param name="caller">Authenticated caller scope.</param>
    /// <param name="boardKey">Optional board override.</param>
    /// <param name="runKey">Optional Multiverse run key filter.</param>
    /// <param name="worlds">Optional world names to keep.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>Multiverse comparison snapshot or an SND-WORKSHOP-* refusal.</returns>
    public async ValueTask<Result<WorkshopCompareSnapshot>> ReadCompare(
        WorkshopCallerScope caller,
        string? boardKey,
        string? runKey,
        IReadOnlyList<string>? worlds,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(caller);
        if (caller.IsConfined)
        {
            return WorkshopErrors.WorkshopScopeRefused.With("workshop_compare is not available to confined card agents");
        }

        var scope = await ResolveAuthorizedScopeAsync(caller, boardKey, cancellationToken).ConfigureAwait(false);
        if (scope.IsError)
        {
            return scope.Error;
        }

        if (await RequireAgentReadAsync(scope.Value.RepoKey, cancellationToken).ConfigureAwait(false) is { } denied)
        {
            return denied;
        }

        var compareResult = await store.GetComparison(scope.Value.BoardKey, cancellationToken).ConfigureAwait(false);
        return compareResult.IsError
            ? compareResult.Error
            : FilterComparison(compareResult.Value, scope.Value, runKey, worlds);
    }

    private static WorkshopCompareSnapshot FilterComparison(
        WorkshopCompareSnapshot? compare,
        ResolvedScope scope,
        string? runKey,
        IReadOnlyList<string>? worlds)
    {
        if (compare is null || (!string.IsNullOrWhiteSpace(runKey) && !string.Equals(compare.RunKey, runKey, StringComparison.Ordinal)))
        {
            return new WorkshopCompareSnapshot(scope.BoardKey, scope.RepoKey, runKey ?? string.Empty, 0, []);
        }

        var branches = worlds is { Count: > 0 }
            ? [.. compare.Branches.Where(b => worlds.Contains(b.World, StringComparer.Ordinal))]
            : compare.Branches;
        return compare with { Branches = branches, DiffCount = branches.Count > 0 ? compare.DiffCount : 0 };
    }

    private async ValueTask<Result<WorkshopEvidenceResult>> ReadSingleEvidenceAsync(WorkshopCallerScope caller, ResolvedScope scope, string evidenceKey, CancellationToken cancellationToken)
    {
        var foundResult = await store.FindEvidence(evidenceKey, cancellationToken).ConfigureAwait(false);
        if (foundResult.IsError)
        {
            return foundResult.Error;
        }

        var found = foundResult.Value;
        if (found is not null && (!string.Equals(found.BoardKey, scope.BoardKey, StringComparison.Ordinal) || !RepoMatchesCaller(caller, found.RepoKey)))
        {
            return WorkshopErrors.WorkshopScopeRefused.With($"evidence '{evidenceKey}' belongs to another board or repo");
        }

        var repoKey = found?.RepoKey ?? scope.RepoKey;
        if (await RequireAgentReadAsync(repoKey, cancellationToken).ConfigureAwait(false) is { } denied)
        {
            return denied;
        }

        return found is null
            ? WorkshopErrors.WorkshopNotFound.With($"evidence '{evidenceKey}' was not found in board '{scope.BoardKey}'")
            : new WorkshopEvidenceResult(scope.BoardKey, repoKey, [found]);
    }

    private async ValueTask<Result<WorkshopCapsuleResult>> ReadSingleCapsuleAsync(WorkshopCallerScope caller, ResolvedScope scope, string capsuleKey, CancellationToken cancellationToken)
    {
        var foundResult = await store.FindCapsule(capsuleKey, cancellationToken).ConfigureAwait(false);
        if (foundResult.IsError)
        {
            return foundResult.Error;
        }

        var found = foundResult.Value;
        if (found is not null && (!string.Equals(found.BoardKey, scope.BoardKey, StringComparison.Ordinal) || !RepoMatchesCaller(caller, found.RepoKey)))
        {
            return WorkshopErrors.WorkshopScopeRefused.With($"capsule '{capsuleKey}' belongs to another board or repo");
        }

        var repoKey = found?.RepoKey ?? scope.RepoKey;
        if (await RequireAgentReadAsync(repoKey, cancellationToken).ConfigureAwait(false) is { } denied)
        {
            return denied;
        }

        return found is null
            ? WorkshopErrors.WorkshopNotFound.With($"capsule '{capsuleKey}' was not found in board '{scope.BoardKey}'")
            : new WorkshopCapsuleResult(scope.BoardKey, repoKey, [found]);
    }
}
