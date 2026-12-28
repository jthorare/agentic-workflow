using System.Text.Json.Nodes;
using Aw.Sindri.Core.Graph.Blocks;

namespace Aw.Sindri.Infrastructure.Workflows;

/// <summary>A step's config with the agent that runs it.</summary>
/// <param name="Run">The config; its agent is set when the order gave one.</param>
/// <param name="Chosen">What the run says when the step named no agent ('Antigravity is not installed, so Claude Code was taken.'); null when the step named it.</param>
internal sealed record StepAgent(RunAgentConfig Run, string? Chosen = null)
{
    /// <summary>The step's input as the run shows it, with the agent and why it was taken.</summary>
    /// <param name="config">The step's config.</param>
    /// <returns>The input; null when the step named its agent, so its config already says it.</returns>
    internal Fitted? Told(JsonObject config)
    {
        if (Chosen is null)
        {
            return null;
        }

        var told = config.DeepClone().AsObject();
        told["agent"] = Run.Agent;
        told["agentChosen"] = Chosen;
        return StoredJson.Fit(told.ToJsonString());
    }
}
