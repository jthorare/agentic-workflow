using Aw.Kernel;
using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Loops;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Sessions;

namespace Aw.Sindri.Core.ModelPicks;

/// <summary>Reads whether a session's agent can be replaced at its next turn. Only a 'run_agent' step has a workflow that starts the next session.</summary>
/// <param name="launches">The 'launches' view.</param>
/// <param name="files">The launch's marker files, which hold the waiting pick.</param>
/// <param name="runs">The run of the step.</param>
/// <param name="workflows">The run's revision, for the step's type.</param>
public sealed class SessionPicks(ILaunchViews launches, ILaunchFiles files, IWorkflowRunStore runs, IWorkflowStore workflows)
{
    /// <summary>No workflow step started the session.</summary>
    public const string NotAStep = "Only a running workflow step's agent can be switched here. Switch a card's agent on its card, and the Mate in its panel.";
    /// <summary>The step is a 'run_skill' step.</summary>
    public const string SkillStep = "A skill step's agent can't be switched here.";
    /// <summary>The launch is no longer open.</summary>
    public const string Ended = "This step's agent has ended.";
    /// <summary>A person holds the step.</summary>
    public const string Held = "You hold this step. Hand it back before you switch its agent.";
    /// <summary>The run has no switch left.</summary>
    public const string AtLimit = "This run has switched agents four times, which is the most.";
    /// <summary>The launch, its run or its revision could not be read.</summary>
    public const string Unread = "Sindri can't read this step's run right now.";

    /// <summary>The pick of a session.</summary>
    /// <param name="launch">The launch the session belongs to.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>What can be picked and what waits.</returns>
    public async ValueTask<SessionModelPick> Of(LaunchId launch, CancellationToken cancellationToken)
    {
        var read = await launches.Get(launch, cancellationToken).ConfigureAwait(false);
        var row = read.IsSuccess ? read.Value : null;
        var locked = row is null ? Unread : await Locked(row, cancellationToken).ConfigureAwait(false);
        return new SessionModelPick(row?.Model, files.SwitchPicked(launch), locked);
    }

    /// <summary>The launch of a live session, for a write.</summary>
    /// <param name="snapshot">The sessions.</param>
    /// <param name="session">The session's name.</param>
    /// <returns>The launch, or the refusal.</returns>
    public static Result<LaunchId> LaunchOf(ISessionSnapshot snapshot, SessionRef session)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        if (snapshot.Current is not { } now || SessionRows.Find(now, session) is not { } found)
        {
            return SindriErrors.SessionNotFound.With("no live session has that ref");
        }

        return found.LaunchId is { } launch ? launch : SindriErrors.ModelPickLocked.With(NotAStep);
    }

    private async ValueTask<string?> Locked(LaunchRow row, CancellationToken cancellationToken)
    {
        if (row.Step is not { Run: { } run, Node: { } node } || !WorkflowRunId.TryFrom(run, out var runId))
        {
            return NotAStep;
        }

        if (!files.IsOpen(row.Id))
        {
            return Ended;
        }

        if (files.TakenOver(row.Id))
        {
            return Held;
        }

        return await StepLock(runId, node, cancellationToken).ConfigureAwait(false)
            ?? await AtSwitchLimit(row, runId, cancellationToken).ConfigureAwait(false);
    }

    private async ValueTask<string?> StepLock(WorkflowRunId run, string node, CancellationToken cancellationToken)
    {
        var found = await runs.Get(run, cancellationToken).ConfigureAwait(false);
        if (found.IsError)
        {
            return Unread;
        }

        var revision = await workflows.GetRevision(found.Value.WorkflowId, found.Value.Revision, cancellationToken).ConfigureAwait(false);
        if (revision.IsError)
        {
            return Unread;
        }

        return revision.Value.Spec.Nodes.Any(n => string.Equals(n.Id.Value, node, StringComparison.Ordinal)
            && string.Equals(n.Type, LoopBody.RunAgentType, StringComparison.Ordinal))
            ? null
            : SkillStep;
    }

    // why: the run counts its switches over all its steps, and a switch past the limit ends the step as failed
    private async ValueTask<string?> AtSwitchLimit(LaunchRow row, WorkflowRunId run, CancellationToken cancellationToken)
    {
        var siblings = await launches.ForItem(row.Item, cancellationToken).ConfigureAwait(false);
        if (siblings.IsError)
        {
            return Unread;
        }

        var switched = siblings.Value.Count(other => string.Equals(other.Step.Run, run.Value, StringComparison.Ordinal) && other.Step.Node is { } node
            && NodeRunAddress.Of(run, NodeId.From(node), other.Step.LoopItem).Launches().Skip(1).Contains(other.Id));
        return switched >= NodeRunAddress.MaxPivots ? AtLimit : null;
    }
}
