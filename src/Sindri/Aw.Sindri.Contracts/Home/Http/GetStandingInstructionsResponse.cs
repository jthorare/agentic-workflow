namespace Aw.Sindri.Contracts.Home.Http;

/// <summary>The two texts; empty where none is set.</summary>
/// <param name="All">The text for every agent.</param>
/// <param name="Board">The named board's text.</param>
/// <param name="AllSha256">Lowercase hex SHA-256 of <paramref name="All"/> for optimistic concurrency.</param>
/// <param name="BoardSha256">Lowercase hex SHA-256 of <paramref name="Board"/> for optimistic concurrency.</param>
public sealed record GetStandingInstructionsResponse(string All, string Board, string? AllSha256 = null, string? BoardSha256 = null);
