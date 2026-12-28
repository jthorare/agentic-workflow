namespace Aw.Context.Infrastructure.Linear;

/// <summary>A workflow state of an assigned issue.</summary>
/// <param name="Name">The state's name.</param>
/// <param name="Type">The state's type word.</param>
internal sealed record LinearAssignedState(string? Name, string? Type);
