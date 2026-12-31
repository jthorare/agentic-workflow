namespace Aw.Sindri.Contracts.Boards;

/// <summary>Body of POST /sindri/instructions.</summary>
/// <param name="Text">The new text; empty clears it.</param>
/// <param name="Board">The board id, or null for the global text.</param>
/// <param name="ExpectedSha256">Optional lowercase hex SHA-256 of the previously read text for optimistic concurrency (SND-INST-409 on mismatch).</param>
public sealed record SetStandingInstructionsBody(string Text, string? Board = null, string? ExpectedSha256 = null);
