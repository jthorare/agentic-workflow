namespace Aw.Context.Infrastructure.Linear;

/// <summary>One assigned issue as Linear serves it.</summary>
/// <param name="Id">The uuid.</param>
/// <param name="Identifier">The key.</param>
/// <param name="Title">The title.</param>
/// <param name="UpdatedAt">The last change.</param>
/// <param name="State">The workflow state.</param>
internal sealed record LinearAssignedNode(string Id, string? Identifier, string? Title, DateTimeOffset UpdatedAt, LinearAssignedState? State);
