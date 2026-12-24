namespace Aw.Sindri.Core.Events;

/// <summary>The public form of every board, session-link and worktree event: the board and card it concerns, when it names them. Titles, paths and branches stay in the ledger.</summary>
/// <param name="Board">The board, or null.</param>
/// <param name="Card">The card, or null.</param>
public sealed record BoardEventPublic(string? Board = null, string? Card = null);
