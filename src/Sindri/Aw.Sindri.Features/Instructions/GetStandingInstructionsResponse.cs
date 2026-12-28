namespace Aw.Sindri.Features.Instructions;

/// <summary>The two texts; empty where none is set.</summary>
/// <param name="All">The text for every agent.</param>
/// <param name="Board">The named board's text.</param>
/// <param name="AllVersion">What a write of the general text names as its base; null from a Sindri that hasn't restarted since the command line was updated.</param>
/// <param name="BoardVersion">What a write of the board's text names as its base; the empty text's when no board is named.</param>
internal sealed record GetStandingInstructionsResponse(string All, string Board, string? AllVersion = null, string? BoardVersion = null);
