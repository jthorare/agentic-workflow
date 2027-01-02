using System.Text.Json;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Text;
using Aw.Sindri.Features.Boards;
using Aw.Sindri.Features.Boards.FixProofs;
using Aw.Sindri.Features.Mate;
using Aw.Sindri.Host.Endpoints;

namespace Aw.Sindri.Host.Mcp;

/// <summary>The board routes' fencing: the whole answer through <see cref="McpFencing"/> with <see cref="FencePlan.Boards"/>, or <see cref="FencePlan.BoardCard"/> for one card.</summary>
/// <param name="json">The host's JSON options.</param>
internal sealed class BoardFencing(JsonSerializerOptions json) : IBoardFencing
{
    public IResult Boards(GetBoardsResponse boards) => McpFencing.JsonResult(boards, json, FencePlan.Boards);

    public IResult Outcomes(GetBoardOutcomesResponse outcomes) => McpFencing.JsonResult(outcomes, json, FencePlan.BoardOutcomes);

    public IResult Proof(GetFixProofResponse proof) => McpFencing.JsonResult(proof, json, FencePlan.FixProof);

    public IResult Numbers(GetBoardNumbersResponse numbers) => McpFencing.JsonResult(numbers, json, FencePlan.BoardNumbers);

    public IResult Card(GetBoardCardResponse card) => McpFencing.JsonResult(card, json, FencePlan.BoardCard);

    public IResult Seat(CardAgentSeat seat) => McpFencing.JsonResult(seat, json, FencePlan.BoardCard);

    public IResult BoardCreated(CreateBoardResponse board) => McpFencing.JsonResult(board, json, FencePlan.BoardCreated);

    public IResult CardWritten(BoardCardResponse card) => McpFencing.JsonResult(card, json, FencePlan.BoardCard);

    public IResult CardHandsOff(BoardCardHandsOffResponse card) => McpFencing.JsonResult(card, json, FencePlan.BoardCard);

    public IResult LinearSynced(SyncBoardLinearResponse synced) => McpFencing.JsonResult(synced, json, FencePlan.BoardLinearSynced);

    public IResult Bindings(ListBoardBindingsResponse bindings) => McpFencing.JsonResult(bindings, json, FencePlan.BoardBindings);

    public IResult BindingWritten(BoardBindingResponse binding) => McpFencing.JsonResult(binding, json, FencePlan.BoardBinding);

    public IResult BoardSettings(BoardSettingsResponse settings) => McpFencing.JsonResult(settings, json, FencePlan.BoardCreated);

    public IResult BoardArchived(ArchiveBoardResponse archived) => McpFencing.JsonResult(archived, json, FencePlan.BoardCreated);

    public IResult MateAsk(MateAskView ask) => McpFencing.JsonResult(ask, json, FencePlan.MateAsk);

    public IResult MateAsks(MateAskView[] asks) => McpFencing.JsonArrayResult(asks, json, FencePlan.MateAsk);
}
