using Aw.Kernel.Services;
using Aw.Sindri.Features.Instructions;

namespace Aw.Sindri.Host.Endpoints;

/// <summary>The owner's standing instructions: GET and POST /sindri/instructions. The write is the owner's only.</summary>
internal static class InstructionsEndpoints
{
    internal static RouteGroupBuilder MapInstructionsRead(this RouteGroupBuilder group)
    {
        _ = group.MapGet("/instructions", static async (string? board, IService<GetStandingInstructionsRequest, GetStandingInstructionsResponse> service, CancellationToken ct)
            => (await service.Handle(new GetStandingInstructionsRequest(board), ct).ConfigureAwait(false)).ToHttpResult())
            .WithContract<Contracts.Boards.StandingInstructionsView>();
        return group;
    }

    internal static RouteGroupBuilder MapInstructionsWrite(this RouteGroupBuilder group)
    {
        _ = group.MapPost("/instructions", static async (SetStandingInstructionsRequest request, IService<SetStandingInstructionsRequest, SetStandingInstructionsResponse> service, CancellationToken ct)
            => (await service.Handle(request, ct).ConfigureAwait(false)).ToHttpResult())
            .WithContract<Contracts.Boards.SetStandingInstructionsBody, Contracts.Boards.SetStandingInstructionsResult>();
        return group;
    }
}
