using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Workflow.Engine.Runtime;

namespace Aw.Sindri.Infrastructure.Workflows;

/// <summary>Why a live node session should be closed and its work continued on another agent: someone asked, or its agent ran out of usage and the profile lets Sindri switch.</summary>
/// <param name="files">The launch's marker files.</param>
/// <param name="approved">The live profile: 'workflow.agent.switchOnLimit'.</param>
/// <param name="codex">Reads Codex's records; null never finds a Codex limit.</param>
internal sealed class AgentSwitchSignals(ILaunchFiles files, IApprovedProfile approved, ICodexLimits? codex = null)
{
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

        if (files.SwitchRequested(launch))
        {
            return AgentSessionEnd.SwitchRequested;
        }

        if (!Limited(launch))
        {
            return null;
        }

        return await MaySwitch(cancellationToken).ConfigureAwait(false) ? AgentSessionEnd.UsageLimit : null;
    }

    private bool Limited(LaunchId launch) => files.TurnLimitAt(launch) is not null || CodexStopped(launch);

    private bool CodexStopped(LaunchId launch) =>
        codex is not null && files.SessionNote(launch) is { } note && string.Equals(note.Agent, "codex", StringComparison.Ordinal) && codex.Stopped(note.Worktree, note.Since);

    // why: a profile that can't be read may be the one that turned the switch off
    private async ValueTask<bool> MaySwitch(CancellationToken cancellationToken)
    {
        var latest = await approved.Latest(cancellationToken).ConfigureAwait(false);
        return latest.IsSuccess && !string.Equals(latest.Value?.Profile.Workflow?.Agent?.SwitchOnLimit, WorkflowAgentSettings.Off, StringComparison.Ordinal);
    }
}
