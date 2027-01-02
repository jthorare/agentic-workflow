using Aw.Sindri.Core.Billing;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Workflow.Engine.Runtime;

namespace Aw.Sindri.Infrastructure.Workflows.Activities;

/// <summary>Why a live node session should be closed and its work continued on another agent: someone asked, or its agent ran out of usage and the profile lets Sindri switch.</summary>
/// <param name="files">The launch's marker files.</param>
/// <param name="approved">The live profile: 'workflow.agent.switchOnLimit'.</param>
/// <param name="codex">Reads Codex's records; null never finds a Codex limit.</param>
/// <param name="terminal">Reads the launch's live pane for proxy-level 400 outages; null skips the pane check.</param>
/// <param name="quota">The launches at the daily cap; null finds no pause.</param>
/// <param name="clock">The time.</param>
internal sealed class AgentSwitchSignals(ILaunchFiles files, IApprovedProfile approved, ICodexLimits? codex = null, ILaunchTerminal? terminal = null,
    IExtraUsageStore? quota = null, TimeProvider? clock = null)
{
    internal bool QuotaRefused(LaunchId launch) => files.QuotaRefused(launch);

    internal SwitchPick? Picked(LaunchId launch) => files.SwitchPicked(launch);

    /// <summary>True when a person took the request back after <see cref="Check"/> saw it.</summary>
    /// <param name="launch">The launch.</param>
    /// <param name="why">What the check found.</param>
    /// <returns>Whether the session goes on.</returns>
    internal bool TakenBack(LaunchId launch, AgentSessionEnd why) => why == AgentSessionEnd.SwitchRequested && !files.SwitchRequested(launch);

    /// <summary>Reads the signals once.</summary>
    /// <param name="launch">The launch.</param>
    /// <param name="cancellationToken">Cancels the profile read.</param>
    /// <returns>Why to switch, or null.</returns>
    public async ValueTask<AgentSessionEnd?> Check(LaunchId launch, CancellationToken cancellationToken)
    {
        // why: a person who holds the session decides what happens next; the engine must not close it under them
        if (files.TakenOver(launch))
        {
            return null;
        }

        if (QuotaRefused(launch))
        {
            return AgentSessionEnd.QuotaUnknown;
        }

        // The marker survives polls and worker restarts. Only a finished turn can yield the worktree.
        if (SwitchDue(launch))
        {
            return AgentSessionEnd.SwitchRequested;
        }

        // why: the owner paused this agent at the daily cap, so a limit must not hand its work to another one
        if (!await Limited(launch, cancellationToken).ConfigureAwait(false) || await QuotaPaused(launch, cancellationToken).ConfigureAwait(false))
        {
            return null;
        }

        return await MaySwitch(cancellationToken).ConfigureAwait(false) ? AgentSessionEnd.UsageLimit : null;
    }

    private async ValueTask<bool> QuotaPaused(LaunchId launch, CancellationToken cancellationToken) =>
        quota is not null && await quota.ListAsync((clock ?? TimeProvider.System).GetUtcNow(),
            cancellationToken).ConfigureAwait(false) is { IsSuccess: true } asks
        && asks.Value.Any(a => a.Launch == launch && a.State == ExtraUsageState.Paused);

    private bool SwitchDue(LaunchId launch) =>
        files.SwitchRequested(launch) && !files.ToolRunning(launch) && !files.BackgroundRunning(launch)
        && (files.TurnEndedAt(launch) ?? files.TurnFailedAt(launch) ?? files.TurnLimitAt(launch)) is not null;

    private async ValueTask<bool> Limited(LaunchId launch, CancellationToken cancellationToken) =>
        files.TurnLimitAt(launch) is not null || CodexStopped(launch) || await ProxyLimited(launch, cancellationToken).ConfigureAwait(false);

    private async ValueTask<bool> ProxyLimited(LaunchId launch, CancellationToken cancellationToken) =>
        terminal is not null && !files.ToolRunning(launch)
        && (files.TurnFailedAt(launch) is not null || files.SessionNote(launch) is not { } note || string.Equals(note.Agent, "claude-code", StringComparison.Ordinal))
        && LaunchLimitText.IsProxyLimit(await terminal.Tail(launch, cancellationToken).ConfigureAwait(false));

    private bool CodexStopped(LaunchId launch) =>
        codex is not null && files.SessionNote(launch) is { } note && string.Equals(note.Agent, "codex", StringComparison.Ordinal) && codex.Stopped(note.Worktree, note.Since);

    // why: a profile that can't be read may be the one that turned the switch off
    internal async ValueTask<bool> MaySwitch(CancellationToken cancellationToken)
    {
        var latest = await approved.Latest(cancellationToken).ConfigureAwait(false);
        return latest.IsSuccess && latest.Value?.Profile.Quota?.AutoPivotEnabled != false
            && !string.Equals(latest.Value?.Profile.Workflow?.Agent?.SwitchOnLimit, WorkflowAgentSettings.Off, StringComparison.Ordinal);
    }
}
