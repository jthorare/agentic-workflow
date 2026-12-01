using Aw.Meta.Core.Health;

namespace Aw.Meta.Features.Health;

/// <summary>Everything read from the host in one go.</summary>
/// <param name="Snapshot">The processes.</param>
/// <param name="Resources">Memory, swap and disk.</param>
/// <param name="Locks">The taken heavy-job lock slots.</param>
/// <param name="OomPolicy">The warning when systemd's DefaultOOMPolicy is known and is not continue; null otherwise.</param>
/// <param name="StaleScripts">The warning when an installed heavy or meta-gate-reserve differs from origin/main's copy; null otherwise.</param>
internal sealed record HostReading(HostSnapshot Snapshot, HostResources Resources, IReadOnlyList<HeavyLock> Locks, string? OomPolicy = null, string? StaleScripts = null)
{
    /// <summary>The line naming each installed binary that is stale or unknown against origin/main (#4249); null when all are current.</summary>
    public string? StaleBinaries { get; init; }

    /// <summary>The line naming the hooks over a budget (issue 4256); null when none is, or when the records are not read.</summary>
    public string? HookCosts { get; init; }

    /// <summary>How many times the retry guard was overridden on purpose (problem.overridden events still kept); 0 when never or when the event log is not read.</summary>
    public int ProblemOverrides { get; init; }

    /// <summary>True when more overrides are kept than <see cref="ProblemOverrides"/> counts.</summary>
    public bool ProblemOverridesCapped { get; init; }

    /// <summary>The reasons of the last three overrides, oldest first; null when there are none.</summary>
    public IReadOnlyList<string>? ProblemOverrideReasons { get; init; }
}
