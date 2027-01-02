using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Commands;

namespace Aw.Sindri.Features.Boards;

/// <summary>A board was made.</summary>
/// <param name="Accepted">The command id and the sequence its event was written at (the read-your-writes token).</param>
/// <param name="Board">The board as the views will hold it.</param>
public sealed record CreateBoardResponse(CommandAccepted Accepted, BoardRow Board);
