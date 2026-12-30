using Aw.Kernel;

namespace Aw.Sindri.Core.Workshop;

/// <summary>
/// Enforces Workshop agent tool authorization: default-off 'workshop_agent_read' opt-in (defaults to <see langword="false"/>,
/// refusing reads with 'SND-WORKSHOP-016'), cross-board scope isolation ('SND-WORKSHOP-017'), durable 'op_id'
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
        var scope = ResolveScope(caller, boardKey);
        if (scope.IsError)
        {
            return scope.Error;
        }

        if (await RequireAgentReadAsync(scope.Value.RepoKey, cancellationToken).ConfigureAwait(false) is { } denied)
        {
            return denied;
        }

        var map = await store.GetMap(scope.Value.BoardKey, scope.Value.RepoKey, cancellationToken).ConfigureAwait(false);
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
        var scope = ResolveScope(caller, query.BoardKey);
        if (scope.IsError)
        {
            return scope.Error;
        }

        if (!string.IsNullOrWhiteSpace(query.EvidenceKey))
        {
            return await ReadSingleEvidenceAsync(scope.Value, query.EvidenceKey, cancellationToken).ConfigureAwait(false);
        }

        if (await RequireAgentReadAsync(scope.Value.RepoKey, cancellationToken).ConfigureAwait(false) is { } denied)
        {
            return denied;
        }

        var cap = Math.Clamp(query.Limit ?? DefaultEvidenceLimit, 1, MaxEvidenceLimit);
        var items = await store.ListEvidence(scope.Value.BoardKey, cancellationToken).ConfigureAwait(false);
        var filtered = items
            .Where(e => string.IsNullOrWhiteSpace(query.TraceKey) || string.Equals(e.TraceKey, query.TraceKey, StringComparison.Ordinal))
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
        var scope = ResolveScope(caller, boardKey);
        if (scope.IsError)
        {
            return scope.Error;
        }

        if (!string.IsNullOrWhiteSpace(capsuleKey))
        {
            return await ReadSingleCapsuleAsync(scope.Value, capsuleKey, cancellationToken).ConfigureAwait(false);
        }

        if (await RequireAgentReadAsync(scope.Value.RepoKey, cancellationToken).ConfigureAwait(false) is { } denied)
        {
            return denied;
        }

        var capsules = await store.ListCapsules(scope.Value.BoardKey, cancellationToken).ConfigureAwait(false);
        var filtered = capsules
            .Where(c => string.IsNullOrWhiteSpace(missionFilter) || string.Equals(c.MissionKey, missionFilter, StringComparison.OrdinalIgnoreCase))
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
            return SindriErrors.WorkshopScopeRefused.With("workshop_compare is not available to confined card agents");
        }

        var scope = ResolveScope(caller, boardKey);
        if (scope.IsError)
        {
            return scope.Error;
        }

        if (await RequireAgentReadAsync(scope.Value.RepoKey, cancellationToken).ConfigureAwait(false) is { } denied)
        {
            return denied;
        }

        var compare = await store.GetComparison(scope.Value.BoardKey, cancellationToken).ConfigureAwait(false);
        if (compare is null || (!string.IsNullOrWhiteSpace(runKey) && !string.Equals(compare.RunKey, runKey, StringComparison.Ordinal)))
        {
            return new WorkshopCompareSnapshot(scope.Value.BoardKey, scope.Value.RepoKey, runKey ?? string.Empty, 0, []);
        }

        var branches = worlds is { Count: > 0 }
            ? [.. compare.Branches.Where(b => worlds.Contains(b.World, StringComparer.Ordinal))]
            : compare.Branches;
        return compare with { Branches = branches, DiffCount = branches.Count > 0 ? compare.DiffCount : 0 };
    }

    private async ValueTask<Result<WorkshopEvidenceResult>> ReadSingleEvidenceAsync(ResolvedScope scope, string evidenceKey, CancellationToken cancellationToken)
    {
        var found = await store.FindEvidence(evidenceKey, cancellationToken).ConfigureAwait(false);
        if (found is not null && !string.Equals(found.BoardKey, scope.BoardKey, StringComparison.Ordinal))
        {
            return SindriErrors.WorkshopScopeRefused.With($"evidence '{evidenceKey}' belongs to another board");
        }

        var repoKey = found?.RepoKey ?? scope.RepoKey;
        if (await RequireAgentReadAsync(repoKey, cancellationToken).ConfigureAwait(false) is { } denied)
        {
            return denied;
        }

        return found is null
            ? SindriErrors.WorkshopNotFound.With($"evidence '{evidenceKey}' was not found in board '{scope.BoardKey}'")
            : new WorkshopEvidenceResult(scope.BoardKey, repoKey, [found]);
    }

    private async ValueTask<Result<WorkshopCapsuleResult>> ReadSingleCapsuleAsync(ResolvedScope scope, string capsuleKey, CancellationToken cancellationToken)
    {
        var found = await store.FindCapsule(capsuleKey, cancellationToken).ConfigureAwait(false);
        if (found is not null && !string.Equals(found.BoardKey, scope.BoardKey, StringComparison.Ordinal))
        {
            return SindriErrors.WorkshopScopeRefused.With($"capsule '{capsuleKey}' belongs to another board");
        }

        var repoKey = found?.RepoKey ?? scope.RepoKey;
        if (await RequireAgentReadAsync(repoKey, cancellationToken).ConfigureAwait(false) is { } denied)
        {
            return denied;
        }

        return found is null
            ? SindriErrors.WorkshopNotFound.With($"capsule '{capsuleKey}' was not found in board '{scope.BoardKey}'")
            : new WorkshopCapsuleResult(scope.BoardKey, repoKey, [found]);
    }

    private static Result<ResolvedScope> ResolveScope(WorkshopCallerScope caller, string? requestedBoard)
    {
        ArgumentNullException.ThrowIfNull(caller);
        if (!string.IsNullOrWhiteSpace(caller.BoardKey)
            && !string.IsNullOrWhiteSpace(requestedBoard)
            && !string.Equals(caller.BoardKey, requestedBoard.Trim(), StringComparison.Ordinal))
        {
            return SindriErrors.WorkshopScopeRefused.With($"caller is scoped to board '{caller.BoardKey}' and cannot access board '{requestedBoard.Trim()}'");
        }

        var board = !string.IsNullOrWhiteSpace(requestedBoard)
            ? requestedBoard.Trim()
            : !string.IsNullOrWhiteSpace(caller.BoardKey) ? caller.BoardKey.Trim() : caller.RepoKey?.Trim() ?? "default";
        var repo = !string.IsNullOrWhiteSpace(caller.RepoKey) ? caller.RepoKey.Trim() : board;
        return new ResolvedScope(board, repo);
    }

    private async ValueTask<Error?> RequireAgentReadAsync(string repoKey, CancellationToken cancellationToken)
    {
        var enabled = await store.IsAgentReadEnabled(repoKey, cancellationToken).ConfigureAwait(false);
        return enabled
            ? null
            : SindriErrors.WorkshopAgentReadDisabled.With($"workshop_agent_read is false for '{repoKey}' (reads stay off by default until explicitly enabled)");
    }

    private readonly record struct ResolvedScope(string BoardKey, string RepoKey);
}
