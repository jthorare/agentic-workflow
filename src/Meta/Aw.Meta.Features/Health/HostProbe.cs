using Aw.Kernel;
using Aw.Meta.Core.HookCosts;
using Aw.Meta.Core.Ports;

namespace Aw.Meta.Features.Health;

/// <summary>Reads the host: processes, memory and disk, heavy-job locks, systemd's OOM policy.</summary>
/// <param name="processes">The process table.</param>
/// <param name="resources">Memory, disk and locks.</param>
/// <param name="oom">Reads systemd's OOM policy for the advisory line.</param>
/// <param name="stale">Compares the installed heavy scripts with the checkout's for the advisory line.</param>
/// <param name="binaries">Compares the installed C# binaries and aw-meta with origin/main for the advisory line (#4249).</param>
/// <param name="overrides">Counts the retry guard overrides in the event log for the advisory line; none means none are shown.</param>
/// <param name="hooks">Runs the hook budget check for the advisory line (issue 4256); none means the line is not shown.</param>
internal sealed class HostProbe(IProcessTable processes, IHostResources resources, OomPolicyCheck oom, ScriptStaleCheck stale, BinaryStaleCheck binaries, OverrideCheck? overrides = null, HookBudgetCheck? hooks = null)
{
    internal async ValueTask<Result<HostReading>> Read(CancellationToken cancellationToken)
    {
        var snapshot = await processes.Snapshot(cancellationToken).ConfigureAwait(false);
        var host = await resources.Read(cancellationToken).ConfigureAwait(false);
        var locks = await resources.HeavyLocks(cancellationToken).ConfigureAwait(false);
        if (snapshot.IsError || host.IsError || locks.IsError)
        {
            return snapshot.IsError ? snapshot.Error : host.IsError ? host.Error : locks.Error;
        }

        var (overrideCount, overrideCapped, overrideReasons) = overrides is null ? (0, false, null) : await overrides.Read(cancellationToken).ConfigureAwait(false);
        return new HostReading(snapshot.Value, host.Value, locks.Value, await oom.Warning(cancellationToken).ConfigureAwait(false), await stale.Warning(cancellationToken).ConfigureAwait(false))
        {
            StaleBinaries = await binaries.Warning(cancellationToken).ConfigureAwait(false),
            ProblemOverrides = overrideCount,
            ProblemOverridesCapped = overrideCapped,
            ProblemOverrideReasons = overrideReasons,
            HookCosts = await HookCosts(cancellationToken).ConfigureAwait(false),
        };
    }

    // Advisory: a check that fails (the records or the state can't be read or kept) shows no line and never fails health.
    private async ValueTask<string?> HookCosts(CancellationToken cancellationToken)
    {
        if (hooks is null)
        {
            return null;
        }

        var outcome = await hooks.Run(cancellationToken).ConfigureAwait(false);
        return outcome.IsError ? null : outcome.Value.Line();
    }
}
