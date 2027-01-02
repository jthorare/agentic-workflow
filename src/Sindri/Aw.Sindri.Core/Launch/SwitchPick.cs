namespace Aw.Sindri.Core.Launch;

/// <summary>The agent and model a person picked for a running step's next session (issue 5696).</summary>
/// <param name="Agent">The agent's id.</param>
/// <param name="Model">The model's id, or null for the agent's default.</param>
public sealed record SwitchPick(string Agent, string? Model = null);
