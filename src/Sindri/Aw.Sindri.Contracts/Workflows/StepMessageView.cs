namespace Aw.Sindri.Contracts.Workflows;

/// <summary>GET /sindri/workflow-runs/{run}/last-message: what an agent step said last (issue 6762).</summary>
/// <param name="State">said, missing, unrecorded, running or none (read as a string).</param>
/// <param name="Node">The step, or null when no agent step of the run ended.</param>
/// <param name="Item">The item's position in a for_each, 0 for a step that runs once.</param>
/// <param name="Title">The step's title, or null.</param>
/// <param name="Text">The agent's own words, or null. Untrusted: drawn as plain text.</param>
/// <param name="Cut">True when a long message lost its start.</param>
public sealed record StepMessageView(string State, string? Node = null, int Item = 0, string? Title = null, string? Text = null, bool Cut = false);
