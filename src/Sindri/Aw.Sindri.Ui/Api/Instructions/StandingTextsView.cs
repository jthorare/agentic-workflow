namespace Aw.Sindri.Ui.Api.Instructions;

/// <summary>GET /sindri/instructions: the two texts, empty where none is set.</summary>
/// <param name="All">The text for every agent.</param>
/// <param name="Board">The named board's text.</param>
internal sealed record StandingTextsView(string All, string Board);
