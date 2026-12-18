using Aw.Sindri.Features.Boards;

namespace Aw.Sindri.Host.Endpoints;

/// <summary>Writes a board answer with its free text inside the untrusted fence: for a session caller, and for any caller that sends fence=1 (the Host registers the MCP fence behind this port, as for the todos).</summary>
internal interface IBoardFencing
{
    /// <summary>The answer as a fenced caller reads it.</summary>
    /// <param name="boards">The boards answer.</param>
    /// <returns>The JSON answer with board and card names, PR titles and authors, issue keys and PR refs fenced.</returns>
    public IResult Boards(GetBoardsResponse boards);

    /// <summary>One card's answer as a fenced caller reads it.</summary>
    /// <param name="card">The card answer.</param>
    /// <returns>The JSON answer with the card's title, issue key, reopen reason and conflict notes, and each link's and history line's text, fenced.</returns>
    public IResult Card(GetBoardCardResponse card);

    /// <summary>A created board's answer as a fenced caller reads it.</summary>
    /// <param name="board">The created board answer.</param>
    /// <returns>The JSON answer with the board's name fenced.</returns>
    public IResult BoardCreated(CreateBoardResponse board);

    /// <summary>A card write's answer as a fenced caller reads it.</summary>
    /// <param name="card">The card write answer.</param>
    /// <returns>The JSON answer with the card's untrusted free text fenced.</returns>
    public IResult CardWritten(BoardCardResponse card);

    /// <summary>A hands-off write's answer as a fenced caller reads it.</summary>
    /// <param name="card">The hands-off write answer.</param>
    /// <returns>The JSON answer with the card's untrusted free text fenced.</returns>
    public IResult CardHandsOff(BoardCardHandsOffResponse card);

    /// <summary>A Linear project sync answer as a fenced caller reads it.</summary>
    /// <param name="synced">The Linear project sync answer.</param>
    /// <returns>The JSON answer with the project key fenced.</returns>
    public IResult LinearSynced(SyncBoardLinearResponse synced);
}
