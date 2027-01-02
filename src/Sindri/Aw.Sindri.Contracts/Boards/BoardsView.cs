namespace Aw.Sindri.Contracts.Boards;

/// <summary>GET /sindri/boards and GET /sindri/boards/{board}.</summary>
/// <param name="Boards">Every board, oldest first (also when one board is asked for).</param>
/// <param name="Board">The board asked for, with its cards and open-PR radar; null for the list.</param>
public sealed record BoardsView(IReadOnlyList<BoardRowView>? Boards, ComposedBoardView? Board = null);
