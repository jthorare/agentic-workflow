namespace Aw.Sindri.Ui.Api.Instructions;

/// <summary>GET /sindri/instructions: the two texts, empty where none is set.</summary>
/// <param name="All">The text for every agent.</param>
/// <param name="Board">The named board's text.</param>
/// <param name="AllVersion">The general text's version; null from an older Sindri.</param>
/// <param name="BoardVersion">The board's text's version; null from an older Sindri.</param>
internal sealed record StandingTextsView(string All, string Board, string? AllVersion = null, string? BoardVersion = null);
