using Aw.Kernel;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Profile;

namespace Aw.Sindri.Infrastructure.Workflows;

/// <summary>The agent of a workflow step (L21): the one the step names, else the one its launch already has, else the first of the agreed order that can start here.</summary>
/// <param name="approved">The live profile.</param>
/// <param name="picker">Takes the first agent of the order; null keeps the profile's 'workflow.agent.target'.</param>
/// <param name="launches">The launches so far, so a retry keeps its agent; null looks at none.</param>
internal sealed class StepAgents(IApprovedProfile approved, AgentPicker? picker = null, ILaunchViews? launches = null)
{
    private static readonly AgentId _claude = AgentId.From("claude-code");

    /// <summary>Gets the live profile the step's repo and sandbox settings come from.</summary>
    internal IApprovedProfile Approved { get; } = approved;

    /// <summary>The step's config with its agent.</summary>
    /// <param name="run">The config as the step has it.</param>
    /// <param name="node">The node run.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>The config, and what the run says about an agent the order gave; or why no agent can start.</returns>
    internal async ValueTask<Result<StepAgent>> For(RunAgentConfig run, AgentNodeRef node, CancellationToken cancellationToken)
    {
        if (run.Agent is not null || !node.Ordered || picker is null)
        {
            return new StepAgent(run);
        }

        var pick = await picker.First(agent => Unfit(run, agent), cancellationToken).ConfigureAwait(false);
        var before = await Earlier(node, cancellationToken).ConfigureAwait(false);
        if (before is { } started && (pick.IsError || pick.Value.Agent != started))
        {
            return new StepAgent(run with { Agent = started.Value }, $"{AgentOrder.Name(started)} keeps this step, because the step started on it.");
        }

        return pick.IsError
            ? pick.Error
            : new StepAgent(run with { Agent = pick.Value.Agent.Value }, pick.Value.Why ?? $"{AgentOrder.Name(pick.Value.Agent)} is the first agent of the order that can start here.");
    }

    private static string? Unfit(RunAgentConfig run, AgentId agent) => run.ReadOnlyRepos.Count > 0 && agent != _claude ? "not able to keep other repos read-only" : null;

    // why: a retry or a resume may not move to another agent because one was installed or signed in since
    private async ValueTask<AgentId?> Earlier(AgentNodeRef node, CancellationToken cancellationToken) =>
        launches is not null && await launches.Get(NodeRunAddress.Of(node.Run, node.Node, node.ItemIndex).Launch(), cancellationToken).ConfigureAwait(false) is { IsSuccess: true, Value: { } row }
            ? row.Target
            : null;
}
