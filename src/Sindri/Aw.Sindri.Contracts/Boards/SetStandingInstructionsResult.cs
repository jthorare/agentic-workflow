namespace Aw.Sindri.Contracts.Boards;

/// <summary>Response of POST /sindri/instructions.</summary>
/// <param name="Board">The board id, or null for the global text.</param>
/// <param name="Characters">The stored text length.</param>
public sealed record SetStandingInstructionsResult(string? Board, int Characters);
