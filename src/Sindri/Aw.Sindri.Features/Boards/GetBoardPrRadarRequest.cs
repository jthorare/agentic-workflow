using Aw.Sindri.Core.Commands;

namespace Aw.Sindri.Features.Boards;

/// <summary>The open PRs the radar says are getting left behind (boards spec D14; the Mate's board_pr_radar tool): a read, nothing is stored.</summary>
/// <param name="Board">The board's id to read one board's radar; null reads every board, each PR once.</param>
public sealed record GetBoardPrRadarRequest(string? Board = null) : IQuery<GetBoardPrRadarResponse>;
