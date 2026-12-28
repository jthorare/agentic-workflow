using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Resources;
using Aw.Sindri.Core.Workflow.Engine.Runtime;
using Temporalio.Exceptions;

namespace Aw.Sindri.Infrastructure.Workflows;

/// <summary>
/// The launch that brings an ended node's agent back (issues 5555, 6752): built from the run's own revision, its recorded outputs and the live profile the way the
/// first launch was, for a timer and for a person.
/// </summary>
internal sealed partial class AgentNodeLaunching : IStepResumes
{
    private const string Again = "Run the step again.";

    /// <summary>Starts an ended node's agent again with its saved context (issue 5555): the same worktree, settings and model as its launch, under the follow-up launch id.</summary>
    /// <param name="node">The node run.</param>
    /// <param name="launch">The follow-up launch id.</param>
    /// <param name="ended">The ended session to resume, and the model it ran.</param>
    /// <param name="line">What the agent is told.</param>
    /// <param name="cancellationToken">Cancels the launch.</param>
    /// <returns>The launch's outcome, and what its card is to link. The caller links it: it may hold the card's lock here.</returns>
    public async Task<AgentResumed> Resume(AgentNodeRef node, LaunchId launch, (SessionId Session, string? Model) ended, string line, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(node);
        var read = await reading.Read(node, cancellationToken).ConfigureAwait(false);
        var parsed = RunAgentConfig.Parse(read.Config);
        var run = parsed.IsError || !node.Pivot ? parsed : parsed.Value with { Agent = PivotAgent(node.From) };   // why: a timer resume of the continuation resumes the continuation's agent
        var chosen = run.IsError ? run.Error : await agents.For(run.Value, node, cancellationToken).ConfigureAwait(false);
        var again = chosen.IsError ? chosen.Error : await Rebuilt(read, node, chosen.Value.Run, (launch, ended.Session, ended.Model), cancellationToken).ConfigureAwait(false);
        if (again.IsError)
        {
            return new AgentResumed(new AgentLaunched(Worktree: null, StartHead: null, new AgentLaunchFailure(AgentLaunchFailureKind.StepFailed, again.Error.Code, again.Error.Message)), OnCard: null);
        }

        var (request, placed) = again.Value;
        request = request with
        {
            Step = request.Step is { } step ? step with { Brief = line } : null,
            Task = request.Task is { } task ? task with { Brief = line } : null,
        };
        var resumed = await starting.Start(request, ct => resources.Ensure(read.Run.WorkflowId, read.Spec, ct), cancellationToken).ConfigureAwait(false);
        return new AgentResumed(resumed, OnCard(resumed, request, placed, node, read.Run));
    }

    /// <inheritdoc/>
    public async ValueTask<Result<LaunchRequest>> Rebuild(LaunchRow step, LaunchId launch, SessionId session, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(step);
        if (step.Step is not { Run: { } run, Node: { } name })
        {
            return Refused("Sindri can't tell what settings this step's agent had, so it can't come back.");
        }

        var node = new AgentNodeRef(WorkflowRunId.From(run), NodeId.From(name), step.Step.LoopItem);
        try
        {
            return await ForPerson(node, step, (launch, session), cancellationToken).ConfigureAwait(false);
        }
        catch (ApplicationFailureException unreadable)   // boundary: the run, its revision or the node is no longer readable
        {
            return Refused($"Sindri can't read this step's run any more ({unreadable.Message}).");
        }
    }

    private async ValueTask<Result<LaunchRequest>> ForPerson(AgentNodeRef node, LaunchRow step, (LaunchId Launch, SessionId Session) next, CancellationToken cancellationToken)
    {
        var read = await reading.Read(node, cancellationToken).ConfigureAwait(false);
        if (!read.Spec.Nodes.Any(n => n.Id == node.Node && string.Equals(n.Type, "run_agent", StringComparison.Ordinal)))
        {
            return Refused("A skill step's agent can't come back to its conversation.");
        }

        var parsed = StoredJson.ReadFailure(read.Scope, read.CutNode) is { } unreadable ? unreadable : RunAgentConfig.Parse(read.Config);
        var again = parsed.IsError ? parsed.Error : await Rebuilt(read, node, parsed.Value with { Agent = step.Target.Value }, (next.Launch, next.Session, step.Model), cancellationToken).ConfigureAwait(false);
        var made = again.IsError ? again.Error : await resources.Ensure(read.Run.WorkflowId, read.Spec, cancellationToken).ConfigureAwait(false);
        if (again.IsError || made.IsError)
        {
            return Refused(again.IsError ? again.Error : made.Error);
        }

        return ByHand(again.Value.Request, made.Value);
    }

    // a person sits at it: no first line, and its settings report the resume as a person's session does
    private static LaunchRequest ByHand(LaunchRequest request, ProvisionedResources resources) => RunAgentLaunches.WithResources(request, resources) with
    {
        ByPerson = true,
        Step = request.Step is { } args ? args with { Brief = null, Policy = args.Policy is { } policy ? policy with { ResumeHook = true } : null } : null,
    };

    // the request the step's first launch made, on the worktree it had, as a resume of one conversation
    private async ValueTask<Result<(LaunchRequest Request, Placed Placed)>> Rebuilt(AgentNodeRead read, AgentNodeRef node, RunAgentConfig run, (LaunchId Launch, SessionId Session, string? Model) next, CancellationToken cancellationToken)
    {
        var placed = await Place(run, read.Run, cancellationToken).ConfigureAwait(false);
        if (placed.IsError)
        {
            return placed.Error;
        }

        var request = BuildRequest(read, node, NodeRunAddress.Of(node.Run, node.Node, node.ItemIndex), run, placed.Value);
        request = ContinuedStep.Of(read.Run.Trigger, node.Node, node.ItemIndex)?.Apply(request) ?? request;
        request = request with
        {
            Launch = next.Launch,
            Mode = LaunchMode.Resume,
            Resume = next.Session,
            Step = request.Step is { } step ? step with { Model = next.Model } : null,
            Task = request.Task is { } task ? task with { Model = next.Model } : null,
        };
        return (request, placed.Value);
    }

    // why: never SND-LAUNCH-006, which tells a card the conversation is lost and gets it a new agent without this step's settings
    private static Error Refused(string why) => SindriErrors.WakeAgentUnreachable.With($"{why} {Again}");

    private static Error Refused(Error why) =>
        string.Equals(why.Code, SindriErrors.LaunchNoSession.Code, StringComparison.Ordinal) ? Refused(why.Message) : why with { Message = $"{why.Message} {Again}" };
}
