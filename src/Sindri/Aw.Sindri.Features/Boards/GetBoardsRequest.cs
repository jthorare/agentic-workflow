using Aw.Sindri.Core.Commands;

namespace Aw.Sindri.Features.Boards;

/// <summary>The boards (GET /sindri/boards, GET /sindri/boards/{board}, 'sindri board list|show'; boards spec D14): request class.</summary>
/// <param name="Board">The board's id for one board composed with its open-PR radar; null for the list of boards.</param>
/// <param name="Finished">How many of the board's finished cards to send, newest first; null sends 2; at most 200.</param>
public sealed record GetBoardsRequest(string? Board = null, int? Finished = null) : IQuery<GetBoardsResponse>;
