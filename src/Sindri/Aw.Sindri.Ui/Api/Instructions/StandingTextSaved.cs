namespace Aw.Sindri.Ui.Api.Instructions;

/// <summary>What POST /sindri/instructions answers.</summary>
/// <param name="Board">The board, or null for the general text.</param>
/// <param name="Characters">The stored text's length.</param>
/// <param name="Version">The stored text's version; null from an older Sindri.</param>
internal sealed record StandingTextSaved(string? Board, int Characters, string? Version = null);
