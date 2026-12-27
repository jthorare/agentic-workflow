namespace Aw.Sindri.Core.Boards;

/// <summary>A skill or command a typed '/name' finds.</summary>
/// <param name="Name">The name to type: 'name', or 'plugin:name' for a plugin's.</param>
/// <param name="Description">The first line of what its file says it does, cut; null when it says nothing. Text another person wrote.</param>
public sealed record AgentSkill(string Name, string? Description);
