using Aw.Sindri.Core.Commands;

namespace Aw.Sindri.Features.CreateBoard;

/// <summary>Make a board (POST /sindri/boards, 'sindri board create &lt;name&gt; [--repo R]'; issue 5044): desk class, an agent session may run it; appends 'board.created'.</summary>
/// <param name="Name">The board's name: 1 to 80 characters on one line.</param>
/// <param name="Repo">A repo of the live profile, by its profile name or as 'owner/name': the board's open-PR radar reads it. Null reads every synced repo.</param>
public sealed record CreateBoardRequest(string Name, string? Repo = null) : ICommand<CreateBoardResponse>;
