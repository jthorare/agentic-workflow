using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Features.Boards;
using Aw.Sindri.Features.Boards.FixProofs;
using Aw.Sindri.Features.Mate;

namespace Aw.Sindri.Host.Endpoints;

/// <summary>Writes a board answer with its free text inside the untrusted fence: for a session caller, and for any caller that sends fence=1 (the Host registers the MCP fence behind this port, as for the todos).</summary>
internal interface IBoardFencing
{
    /// <summary>The answer as a fenced caller reads it.</summary>
    /// <param name="boards">The boards answer.</param>
    /// <returns>The JSON answer with board and card names, PR titles and authors, issue keys and PR refs fenced.</returns>
    public IResult Boards(GetBoardsResponse boards);

    /// <summary>A board's numbers as a fenced caller reads them.</summary>
    /// <param name="numbers">The numbers.</param>
    /// <returns>The JSON answer with the board's name, card titles and step names fenced.</returns>
    public IResult Numbers(GetBoardNumbersResponse numbers);

    /// <summary>A board's outcomes.</summary>
    public IResult Outcomes(GetBoardOutcomesResponse outcomes);

    public IResult Proof(GetFixProofResponse proof);

    /// <summary>One card's answer as a fenced caller reads it.</summary>
    /// <param name="card">The card answer.</param>
    /// <returns>The JSON answer with the card's title, issue key, reopen reason and conflict notes, and each link's and history line's text, fenced.</returns>
    public IResult Card(GetBoardCardResponse card);

    /// <summary>A card's seat as a fenced caller reads it.</summary>
    /// <param name="seat">The seat answer.</param>
    /// <returns>The JSON answer with waiting messages, terminal output, question choices, refusal detail and recovery lines fenced.</returns>
    public IResult Seat(CardAgentSeat seat);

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

    /// <summary>A board bindings list answer as a fenced caller reads it.</summary>
    /// <param name="bindings">The board bindings answer.</param>
    /// <returns>The JSON answer with untrusted free text in bindings fenced.</returns>
    public IResult Bindings(ListBoardBindingsResponse bindings);

    /// <summary>A board binding write answer as a fenced caller reads it.</summary>
    /// <param name="binding">The board binding write answer.</param>
    /// <returns>The JSON answer with untrusted free text in the binding fenced.</returns>
    public IResult BindingWritten(BoardBindingResponse binding);

    /// <summary>A board settings write answer as a fenced caller reads it.</summary>
    /// <param name="settings">The board settings write answer.</param>
    /// <returns>The JSON answer with the board's name fenced.</returns>
    public IResult BoardSettings(BoardSettingsResponse settings);

    /// <summary>A board archive/restore write answer as a fenced caller reads it.</summary>
    /// <param name="archived">The board archive write answer.</param>
    /// <returns>The JSON answer with the board's name fenced.</returns>
    public IResult BoardArchived(ArchiveBoardResponse archived);

    /// <summary>A card-agent question to the home Mate and its answer as a fenced caller reads them (issue 6109).</summary>
    /// <param name="ask">The ask view.</param>
    /// <returns>The JSON answer with question and answer fenced.</returns>
    public IResult MateAsk(MateAskView ask);

    /// <summary>Open card-agent questions to the home Mate as a fenced caller reads them.</summary>
    /// <param name="asks">The open ask views.</param>
    /// <returns>The JSON array with every question and answer fenced.</returns>
    public IResult MateAsks(MateAskView[] asks);
}
