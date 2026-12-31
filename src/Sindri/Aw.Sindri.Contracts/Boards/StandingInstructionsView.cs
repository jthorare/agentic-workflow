namespace Aw.Sindri.Contracts.Boards;

/// <summary>The owner's standing instructions (GET /sindri/instructions).</summary>
/// <param name="All">The text for every agent; empty when unset.</param>
/// <param name="Board">The named board's text; empty when unset.</param>
/// <param name="AllSha256">Lowercase hex SHA-256 of <paramref name="All"/>, when reported by the host.</param>
/// <param name="BoardSha256">Lowercase hex SHA-256 of <paramref name="Board"/>, when reported by the host.</param>
public sealed record StandingInstructionsView(string All, string Board, string? AllSha256 = null, string? BoardSha256 = null);
