using System.Text.Json;
using Aw.Kernel.Services;
using Aw.Sindri.Features.Boards;

namespace Aw.Sindri.Host.Endpoints;

/// <summary>The shared boards (seam C): GET /sindri/boards/definitions and POST /sindri/boards/{board}/definition. Both are a contract for now and refuse with SND-BOARD-012.</summary>
internal static class BoardDefinitionEndpoints
{
    internal static RouteGroupBuilder MapBoardDefinitionReads(this RouteGroupBuilder group)
    {
        _ = group.MapGet("/boards/definitions", static async (IService<ListBoardDefinitionsRequest, ListBoardDefinitionsResponse> service, CancellationToken ct)
            => (await service.Handle(new ListBoardDefinitionsRequest(), ct).ConfigureAwait(false)).ToHttpResult());
        return group;
    }

    internal static RouteGroupBuilder MapBoardDefinitionWrites(this RouteGroupBuilder group)
    {
        _ = group.MapPost("/boards/{board}/definition", static async (string board, ApplyBoardDefinitionBody body, IService<ApplyBoardDefinitionRequest, ApplyBoardDefinitionResponse> service, CancellationToken ct)
            => (await service.Handle(new ApplyBoardDefinitionRequest(board, body.Definition, body.Settings, body.DryRun, body.Adopt), ct).ConfigureAwait(false)).ToHttpResult());
        return group;
    }

    internal sealed record ApplyBoardDefinitionBody(string Definition, IReadOnlyDictionary<string, JsonElement> Settings, bool DryRun = false, bool Adopt = false);
}
