using Aw.Kernel;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Instructions;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Resources;
using Aw.Sindri.Core.Workflow.Engine.Runtime;

namespace Aw.Sindri.Infrastructure.Workflows.Activities;

/// <summary>Asks the launcher for a node's session and records the outcome (split from <see cref="AgentNodeLaunching"/>, #2532): the worktree and start commit, or the failure.</summary>
/// <param name="launcher">Starts the session, waiting when the cap is reached.</param>
/// <param name="recorder">Records 'launch.started' and 'launch.failed'.</param>
/// <param name="diff">Reads the start commit.</param>
/// <param name="ended">Answers for a launch whose session already ended, so a retry starts no second agent.</param>
/// <param name="files">Notes a node launch's agent and worktree for the watches.</param>
/// <param name="picker">Picks the model for graph node launches when 'workflow.agent.pick' is on, and checks one the step names; null skips both.</param>
/// <param name="standing">Adds the owner's standing instructions to a node launch's brief; null adds none.</param>
internal sealed class AgentLaunchStart(AgentLaunchWaiting launcher, AgentLaunchRecorder recorder, IRunDiff diff, AgentLaunchEnded ended, ModelPicker? picker = null, ILaunchFiles? files = null, IStandingInstructions? standing = null)
{
    /// <summary>Launches the session.</summary>
    /// <param name="request">The launch.</param>
    /// <param name="cancellationToken">Cancels the launch.</param>
    /// <returns>The worktree and start commit, or the failure, or that the session cap made it wait.</returns>
    public async Task<AgentLaunched> Start(LaunchRequest request, CancellationToken cancellationToken)
    {
        if (await ended.Find(request, cancellationToken).ConfigureAwait(false) is { } over)
        {
            return over;
        }

        return await Launch(request, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Launches the session with the workflow's resources, made only once the session is known not to have ended (#2586): a retry after the end never fails on them.</summary>
    /// <param name="request">The launch, without the resources.</param>
    /// <param name="resources">Makes the workflow's declared resources exist; idempotent.</param>
    /// <param name="cancellationToken">Cancels the launch.</param>
    /// <returns>The worktree and start commit, or the failure, or that the session cap made it wait.</returns>
    public async Task<AgentLaunched> Start(LaunchRequest request, Func<CancellationToken, ValueTask<Result<ProvisionedResources>>> resources, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(resources);
        if (await ended.Find(request, cancellationToken).ConfigureAwait(false) is { } over)
        {
            return over;
        }

        var ensured = await resources(cancellationToken).ConfigureAwait(false);
        return ensured.IsError
            ? new AgentLaunched(Worktree: null, StartHead: null, new AgentLaunchFailure(AgentLaunchFailureKind.StepFailed, ensured.Error.Code, ensured.Error.Message))
            : await Launch(RunAgentLaunches.WithResources(request, ensured.Value), cancellationToken).ConfigureAwait(false);
    }

    private async Task<AgentLaunched> Launch(LaunchRequest request, CancellationToken cancellationToken)
    {
        var (resolved, failure) = await Resolved(request, cancellationToken).ConfigureAwait(false);
        if (failure is not null)
        {
            return failure;
        }

        request = resolved;
        var result = await launcher.Launch(request, cancellationToken).ConfigureAwait(false);
        if (AgentLaunched.Waits(result))
        {
            return AgentLaunched.StillWaiting(result as FailedLaunch);
        }

        switch (result)
        {
            case StartedLaunch started:
                await recorder.Started(request, started, cancellationToken).ConfigureAwait(false);
                if (request.Node is not null)
                {
                    // why: RequestFor always names the worktree
                    files?.NoteSession(request.Launch, request.Agent.Value, request.Worktree!);
                }

                var head = await diff.Head(request.Worktree!, cancellationToken).ConfigureAwait(false);   // why: RequestFor always names the worktree
                return new AgentLaunched(request.Worktree, head.IsError ? null : head.Value, Failure: null, Model: request.Step?.Model, Agent: request.Agent.Value, RunDirectory: started.RunDirectory);   // a worktree with no HEAD leaves the diff signal unmeasured
            case FailedLaunch failed:
                await recorder.Failed(request, failed, cancellationToken).ConfigureAwait(false);
                return new AgentLaunched(Worktree: null, StartHead: null, AgentLaunchFailures.Of(failed));
            default:
                throw new InvalidOperationException($"the launcher answered {result.GetType().Name}");
        }
    }

    // the model first, which reads the step's own words, then the owner's text
    private async Task<(LaunchRequest Request, AgentLaunched? Failure)> Resolved(LaunchRequest request, CancellationToken cancellationToken)
    {
        var picked = await PickModel(request, cancellationToken).ConfigureAwait(false);
        return picked.Failure is null ? await Told(picked.Request, cancellationToken).ConfigureAwait(false) : picked;
    }

    // the owner's general text, after the step's brief; a skill launch keeps its one '/skill args' line, where more text would be arguments
    private async Task<(LaunchRequest Request, AgentLaunched? Failure)> Told(LaunchRequest request, CancellationToken cancellationToken)
    {
        if (standing is null || request.Skill is not null || request.Step is not { Brief: { } brief } step)
        {
            return (request, null);
        }

        var texts = await standing.Read(board: null, cancellationToken).ConfigureAwait(false);
        if (texts.IsError)
        {
            return (request, new AgentLaunched(Worktree: null, StartHead: null, new AgentLaunchFailure(AgentLaunchFailureKind.StepFailed, texts.Error.Code, texts.Error.Message)));
        }

        return (request with
        {
            Step = step with { Brief = texts.Value.Appended(brief) },
            Task = request.Task is { } task ? task with { Brief = texts.Value.Appended(task.Brief) } : null,
        }, null);
    }

    private async Task<(LaunchRequest Request, AgentLaunched? Failure)> PickModel(LaunchRequest request, CancellationToken cancellationToken)
    {
        if (picker is null || request.Node is null || request.Step is not { } step)
        {
            return (request, null);
        }

        var chosen = await picker.PickForNode(request, cancellationToken).ConfigureAwait(false);
        if (chosen.Refusal is { } refusal)
        {
            if (!string.Equals(refusal.Code, Core.SindriErrors.QuotaCapReached.Code, StringComparison.Ordinal))
            {
                await recorder.Failed(request, new FailedLaunch(refusal, LaunchStage.Host), cancellationToken).ConfigureAwait(false);
            }
            return (request, new AgentLaunched(Worktree: null, StartHead: null, new AgentLaunchFailure(AgentLaunchFailureKind.Park, refusal.Code, refusal.Message)));
        }

        return chosen.Model is { } model
            ? (WithModel(request, step, model), null)
            : (request, null);
    }

    private static LaunchRequest WithModel(LaunchRequest request, StepArgs step, string model) =>
        request with
        {
            Step = step with { Model = model },
            Task = request.Task is { } task ? task with { Model = model } : null,
        };
}
