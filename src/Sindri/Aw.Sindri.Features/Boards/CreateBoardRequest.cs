using Aw.Sindri.Core.Commands;

namespace Aw.Sindri.Features.Boards;

/// <summary>Make a board (POST /sindri/boards, 'sindri board create &lt;name&gt; [--repo R] [--project &lt;key&gt;] [--columns &lt;names&gt;]'; issue 5044, 5524): desk class, an agent session may run it; appends 'board.created'.</summary>
/// <param name="Name">The board's name: 1 to 80 characters on one line.</param>
/// <param name="Repo">A repo of the live profile, by its profile name or as 'owner/name': the board's open-PR radar reads it. Null reads every synced repo.</param>
/// <param name="AssignedToMe">True for a board of the connected Linear user's open assigned issues; not with a project.</param>
/// <param name="ProjectKey">Optional Linear project key ('linear:project/&lt;id&gt;' or an attached project id 'prj_...'): links the board to that Linear project and pulls its issues.</param>
/// <param name="Columns">Optional column names, left to right: 2 to 12, each 1 to 40 characters on one line, none twice (case ignored). Null gives the default columns.</param>
public sealed record CreateBoardRequest(string Name, string? Repo = null, string? ProjectKey = null, bool AssignedToMe = false, IReadOnlyList<string>? Columns = null) : ICommand<CreateBoardResponse>;
