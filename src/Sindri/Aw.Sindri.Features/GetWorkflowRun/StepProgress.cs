using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;

namespace Aw.Sindri.Features.GetWorkflowRun;

/// <summary>Since when a step that has not ended runs, and what its agent is doing (issue 6293).</summary>
internal static class StepProgress
{
    /// <summary>Adds the progress members to a row that has not ended; an ended row comes back as it is.</summary>
    /// <param name="view">The row as served so far; a set <see cref="NodeRunView.Agent"/> says its agent node runs now.</param>
    /// <param name="row">The stored row.</param>
    /// <param name="now">The time of the read.</param>
    /// <param name="files">The per-launch files the session's hooks write.</param>
    /// <returns>The row.</returns>
    internal static NodeRunView Add(NodeRunView view, NodeRun row, DateTimeOffset now, ILaunchFiles files)
    {
        if (row.EndedAt is not null || row.Status is not (NodeRunStatus.Running or NodeRunStatus.Waiting))
        {
            return view;
        }

        return view with
        {
            StartedAt = row.StartedAt,
            RunningSeconds = row.StartedAt is { } begun ? Math.Floor((now - begun).TotalSeconds) : null,
            Activity = view.Agent is null ? null : Activity(row, files),
        };
    }

    private static AgentActivity? Activity(NodeRun row, ILaunchFiles files)
    {
        var address = NodeRunAddress.Of(row.RunId, row.NodeId);
        var launch = files.IsOpen(address.PivotLaunch()) ? address.PivotLaunch() : address.Launch();
        if (Doing(launch, files) is not { } sign)
        {
            return null;
        }

        var note = files.SessionNote(launch);
        return new AgentActivity(sign.Doing, sign.Since, note?.Agent, note?.Worktree);
    }

    // The most telling sign first: a queued or running call explains a quiet step better than the turn's own times. No sign says nothing.
    private static (string Doing, DateTimeOffset? Since)? Doing(LaunchId launch, ILaunchFiles files)
    {
        if (files.LockWait(launch) is { } wait)
        {
            // why: the wait file is the session's own to write, so its word is only matched, never served. The heavy-job lock is the build slot (#6437).
            return (string.Equals(wait.Lock, "qa-stack", StringComparison.Ordinal) ? "queued for the qa-stack lock" : "waiting for a build slot", wait.Since);
        }

        if (files.ToolRunning(launch))
        {
            return ("running a command or tool", null);
        }

        if (files.BackgroundRunning(launch))
        {
            return ("waiting for its own background work", files.TurnEndedAt(launch));
        }

        if (files.TurnFailedAt(launch) is { } failed)
        {
            return ("its last turn failed", failed);
        }

        if (files.TurnEndedAt(launch) is { } ended)
        {
            return ("ended its turn", ended);
        }

        return files.PromptedAt(launch) is { } prompted ? ("working", prompted) : null;
    }
}
