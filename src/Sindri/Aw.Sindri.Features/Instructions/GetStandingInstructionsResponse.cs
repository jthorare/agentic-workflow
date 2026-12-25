namespace Aw.Sindri.Features.Instructions;

/// <summary>The two texts; empty where none is set.</summary>
/// <param name="All">The text for every agent.</param>
/// <param name="Board">The named board's text.</param>
internal sealed record GetStandingInstructionsResponse(string All, string Board);
