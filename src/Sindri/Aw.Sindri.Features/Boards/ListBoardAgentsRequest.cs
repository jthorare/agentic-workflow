using Aw.Sindri.Core.Commands;

namespace Aw.Sindri.Features.Boards;

/// <summary>Reads the agents a person can choose for a card that is not on the board yet (issue 7014).</summary>
/// <param name="Board">The board id.</param>
internal sealed record ListBoardAgentsRequest(string Board) : IQuery<ListBoardAgentsResponse>;
