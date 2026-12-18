using System.Text.Json;
using Aw.Sindri.Features.Boards;
using Aw.Sindri.Host.Endpoints;

namespace Aw.Sindri.Host.Mcp;

/// <summary>The board route's fencing: the whole answer through <see cref="McpFencing"/> with <see cref="FencePlan.Boards"/>.</summary>
/// <param name="json">The host's JSON options.</param>
internal sealed class BoardFencing(JsonSerializerOptions json) : IBoardFencing
{
    public IResult Boards(GetBoardsResponse boards) => McpFencing.JsonResult(boards, json, FencePlan.Boards);
}
