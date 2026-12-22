namespace Aw.Sindri.Infrastructure.Workflows;

/// <summary>What the publication activities answer.</summary>
/// <param name="Head">The PR head on origin; null when it couldn't be read.</param>
/// <param name="Holds">True when the head holds the fix.</param>
/// <param name="Closed">True when the forge says the PR is merged or closed.</param>
internal sealed record PrPublicationState(string? Head, bool Holds, bool Closed = false);
