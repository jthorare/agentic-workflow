namespace Aw.Sindri.Features.Boards;

/// <summary>One model of an agent (issue 5696).</summary>
/// <param name="Id">The id that the agent's model flag takes.</param>
/// <param name="Name">The name on screen.</param>
/// <param name="Effort">How hard the model can think; null when it has no such choice, or Sindri doesn't know it. It is never guessed from the model's name.</param>
internal sealed record AgentChoiceModel(string Id, string Name, AgentChoiceEffort? Effort = null);
