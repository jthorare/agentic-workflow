using System.Text.Json;
using Aw.Kernel.Json;
using Aw.Sindri.Features.Boards;
using Aw.Sindri.Host.Endpoints;

namespace Aw.Sindri.Host.Mcp;

/// <summary>The board routes' fencing: the whole answer through <see cref="McpFencing"/> with <see cref="FencePlan.Boards"/>, or <see cref="FencePlan.BoardCard"/> for one card.</summary>
/// <param name="json">The host's JSON options.</param>
internal sealed class BoardFencing(JsonSerializerOptions json) : IBoardFencing
{
    public IResult Boards(GetBoardsResponse boards)
    {
        using var document = JsonDocument.Parse(AwJson.Serialize(boards, json));
        return TypedResults.Text(McpFencing.Apply(document.RootElement, FencePlan.Boards).GetRawText(), "application/json", System.Text.Encoding.UTF8);
    }

    public IResult Card(GetBoardCardResponse card)
    {
        using var document = JsonDocument.Parse(AwJson.Serialize(card, json));
        return TypedResults.Text(McpFencing.Apply(document.RootElement, FencePlan.BoardCard).GetRawText(), "application/json", System.Text.Encoding.UTF8);
    }
}
