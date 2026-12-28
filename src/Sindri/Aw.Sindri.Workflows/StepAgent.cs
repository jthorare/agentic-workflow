using Aw.Sindri.Core.Graph.Blocks;

namespace Aw.Sindri.Infrastructure.Workflows;

/// <summary>A step's config with the agent that runs it.</summary>
/// <param name="Run">The config; its agent is set when the order gave one.</param>
/// <param name="Chosen">What the run says when the step named no agent ('Antigravity is not installed, so Claude Code was taken.'); null when the step named it.</param>
internal sealed record StepAgent(RunAgentConfig Run, string? Chosen = null);
