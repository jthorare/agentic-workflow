using System.Text.Json;
using Aw.Kernel.Json;
using Aw.Sindri.Features.Boards;
using Aw.Sindri.Host.Endpoints;
using Microsoft.AspNetCore.Http.HttpResults;

namespace Aw.Sindri.Host.Mcp;

/// <summary>The board routes' fencing: the whole answer through <see cref="McpFencing"/> with <see cref="FencePlan.Boards"/>, or <see cref="FencePlan.BoardCard"/> for one card.</summary>
/// <param name="json">The host's JSON options.</param>
internal sealed class BoardFencing(JsonSerializerOptions json) : IBoardFencing
{
    public IResult Boards(GetBoardsResponse boards) => Apply(boards, FencePlan.Boards);

    public IResult Card(GetBoardCardResponse card) => Apply(card, FencePlan.BoardCard);

    private ContentHttpResult Apply<T>(T value, FencePlan plan)
    {
        using var document = JsonDocument.Parse(AwJson.Serialize(value, json));
        return TypedResults.Text(McpFencing.Apply(document.RootElement, plan).GetRawText(), "application/json", System.Text.Encoding.UTF8);
    }
}
