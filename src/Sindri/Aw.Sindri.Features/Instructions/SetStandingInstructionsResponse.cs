namespace Aw.Sindri.Features.Instructions;

/// <summary>What is stored now.</summary>
/// <param name="Board">The board, or null for the general text.</param>
/// <param name="Characters">The text's length.</param>
/// <param name="Version">The stored text's version; null from a Sindri that hasn't restarted since the command line was updated.</param>
internal sealed record SetStandingInstructionsResponse(string? Board, int Characters, string? Version = null);
