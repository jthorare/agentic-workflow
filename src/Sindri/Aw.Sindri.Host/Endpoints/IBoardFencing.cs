using Aw.Sindri.Features.Boards;

namespace Aw.Sindri.Host.Endpoints;

/// <summary>Writes a board answer with its free text inside the untrusted fence: for a session caller, and for any caller that sends fence=1 (the Host registers the MCP fence behind this port, as for the todos).</summary>
internal interface IBoardFencing
{
    /// <summary>The answer as a fenced caller reads it.</summary>
    /// <param name="boards">The boards answer.</param>
    /// <returns>The JSON answer with board and card names, PR titles and authors, issue keys and PR refs fenced.</returns>
    public IResult Boards(GetBoardsResponse boards);
}
