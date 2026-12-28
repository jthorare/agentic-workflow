using Aw.Sindri.Core.Commands;

namespace Aw.Sindri.Features.Boards;

/// <summary>Read one board's numbers (GET /sindri/boards/{board}/numbers, 'sindri board numbers').</summary>
/// <param name="Board">The board's id.</param>
/// <param name="Since">The start of the period: '7d', a date or an RFC 3339 time.</param>
/// <param name="Public">Numbers only: no board name, card title or workflow name.</param>
public sealed record GetBoardNumbersRequest(string Board, string Since, bool Public = false) : IQuery<GetBoardNumbersResponse>;
