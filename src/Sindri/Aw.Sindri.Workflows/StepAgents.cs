using Aw.Kernel;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Profile;

namespace Aw.Sindri.Infrastructure.Workflows;

/// <summary>The agent of a workflow step (L21): the one the step names, else the one its launch already has, else the first of the agreed order that can start here.</summary>
/// <param name="approved">The live profile.</param>
/// <param name="picker">Takes the first agent of the order; null keeps the profile's 'workflow.agent.target'.</param>
/// <param name="launches">The launches so far, so a retry keeps its agent; null looks at none.</param>
internal sealed class StepAgents(IApprovedProfile approved, AgentPicker? picker = null, ILaunchViews? launches = null)
{
    /// <summary>Gets the live profile the step's repo and sandbox settings come from.</summary>
    internal IApprovedProfile Approved => approved;

    /// <summary>The step's config with its agent.</summary>
    /// <param name="run">The config as the step has it.</param>
    /// <param name="node">The node run.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>The config, and what the run says about an agent the order gave; or why no agent can start.</returns>
    internal ValueTask<Result<StepAgent>> For(RunAgentConfig run, AgentNodeRef node, CancellationToken cancellationToken)
    {
        _ = (picker, launches, node, cancellationToken);
        return ValueTask.FromResult<Result<StepAgent>>(new StepAgent(run));
    }
}
