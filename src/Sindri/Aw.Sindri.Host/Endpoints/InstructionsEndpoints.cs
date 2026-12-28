using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Features.Instructions;

namespace Aw.Sindri.Host.Endpoints;

/// <summary>The owner's standing instructions: GET and POST /sindri/instructions. The write is the owner's only.</summary>
internal static class InstructionsEndpoints
{
    internal static RouteGroupBuilder MapInstructionsRead(this RouteGroupBuilder group)
    {
        _ = group.MapGet("/instructions", static async (string? board, IService<GetStandingInstructionsRequest, GetStandingInstructionsResponse> service, CancellationToken ct)
            => (await service.Handle(new GetStandingInstructionsRequest(board), ct).ConfigureAwait(false)).ToHttpResult());
        return group;
    }

    internal static RouteGroupBuilder MapInstructionsWrite(this RouteGroupBuilder group)
    {
        _ = group.MapPost("/instructions", static async (SetStandingInstructionsRequest request, IService<SetStandingInstructionsRequest, SetStandingInstructionsResponse> service, CancellationToken ct)
            => Answer(await service.Handle(request, ct).ConfigureAwait(false)));
        return group;
    }

    // why: the common writer cuts a problem's members short, and a cut currentText would be saved over the real one. It is the owner's own text, which
    // the read on this route serves whole, and only the owner gets this refusal.
    private static IResult Answer(Result<SetStandingInstructionsResponse> result) =>
        result.IsError && string.Equals(result.Error.Code, SindriErrors.StandingTextStale.Code, StringComparison.Ordinal) && result.Error.Extensions is { } members
            ? TypedResults.Problem(title: result.Error.Code, detail: result.Error.Message, statusCode: StatusCodes.Status409Conflict,
                extensions: members.ToDictionary(static m => m.Key, static m => (object?)m.Value, StringComparer.Ordinal))
            : result.ToHttpResult();
}
