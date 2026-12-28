using Aw.Sindri.Core.Boards;

namespace Aw.Sindri.Features.Boards;

/// <summary>A board's numbers for one period.</summary>
/// <param name="Board">The board's name; null in the public form.</param>
/// <param name="Since">The period's start.</param>
/// <param name="Until">The period's end.</param>
/// <param name="Numbers">The numbers.</param>
public sealed record GetBoardNumbersResponse(string? Board, DateTimeOffset Since, DateTimeOffset Until, BoardNumbers Numbers);
