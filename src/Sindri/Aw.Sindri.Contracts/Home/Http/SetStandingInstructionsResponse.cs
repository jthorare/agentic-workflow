namespace Aw.Sindri.Contracts.Home.Http;

/// <summary>What is stored now.</summary>
/// <param name="Board">The board, or null for the general text.</param>
/// <param name="Characters">The text's length.</param>
public sealed record SetStandingInstructionsResponse(string? Board, int Characters);
