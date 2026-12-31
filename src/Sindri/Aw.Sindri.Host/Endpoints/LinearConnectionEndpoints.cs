using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Features.LinearConnection;

namespace Aw.Sindri.Host.Endpoints;

/// <summary>
/// Settings, Connections, Linear (Linear hub spec 2026-11-04 §3): the connection read, the team list for a pasted key, the key save and the write key's removal. A person and an agent session may call every route; a session's connection read has the team names inside the untrusted fence.
/// A key refused by Linear answers 502 (Linear's answer, not ours), a keychain that took nothing 422.
/// </summary>
internal static class LinearConnectionEndpoints
{
    internal static RouteGroupBuilder MapGetLinearConnection(this RouteGroupBuilder group)
    {
        _ = group.MapGet("/linear/connection", static async Task<IResult> (IService<GetLinearConnectionRequest, LinearConnectionView> service, ICallerContextAccessor callers, ILinearIssueFencing fencing, CancellationToken ct) =>
        {
            var result = await service.Handle(new GetLinearConnectionRequest(), ct).ConfigureAwait(false);
            return result.IsSuccess && callers.Current?.Class == CallerClass.Session ? fencing.Connection(result.Value) : Refusal(result) ?? result.ToHttpResult();
        })
            .WithContract<Contracts.Linear.LinearConnection>();
        return group;
    }

    internal static RouteGroupBuilder MapLinearConnectionWrites(this RouteGroupBuilder group)
    {
        _ = group.MapPost("/linear/connection/teams", static async (ListLinearTeamsRequest request, IService<ListLinearTeamsRequest, ListLinearTeamsResponse> service, CancellationToken ct) =>
        {
            var result = await service.Handle(request, ct).ConfigureAwait(false);
            return Refusal(result) ?? result.ToHttpResult();
        })
            .WithContract<Contracts.Linear.LinearTeamsBody, Contracts.Linear.LinearTeamChoices>();
        _ = group.MapPost("/linear/connection", static async (SaveLinearConnectionRequest request, IService<SaveLinearConnectionRequest, SaveLinearConnectionResponse> service, CancellationToken ct) =>
        {
            var result = await service.Handle(request, ct).ConfigureAwait(false);
            return Refusal(result) ?? result.ToHttpResult();
        })
            .WithContract<Contracts.Linear.LinearConnectBody, Contracts.Linear.LinearConnected>();
        _ = group.MapDelete("/linear/connection/write", static async (IService<RemoveLinearWriteKeyRequest, RemoveLinearWriteKeyResponse> service, CancellationToken ct) =>
        {
            var result = await service.Handle(new RemoveLinearWriteKeyRequest(), ct).ConfigureAwait(false);
            return Refusal(result) ?? result.ToHttpResult();
        })
            .WithContract<Contracts.Linear.LinearDisconnected>();
        return group;
    }

    // why: the status follows who is wrong. Linear answered no or gibberish (502), or the keychain took nothing (422); the kinds' own statuses (400, 403, 503) are right for the rest, so those return null.
    // Called from the route lambdas, with ToHttpResult, so Endpoints never names the host namespace's HttpResults from a method of its own (ARCH-CYCLE-001); the 502 and 422 are built here with the same title, detail and status HttpResults.Problem gives.
    private static Microsoft.AspNetCore.Http.HttpResults.ProblemHttpResult? Refusal<T>(Result<T> result) => result.IsSuccess ? null : result.Error.Code switch
    {
        "SND-LINEAR-004" or "SND-CONTEXT-072" => Refused(result.Error, StatusCodes.Status502BadGateway),
        "SND-LINEAR-014" => Refused(result.Error, StatusCodes.Status422UnprocessableEntity),
        _ => null,
    };

    private static Microsoft.AspNetCore.Http.HttpResults.ProblemHttpResult Refused(Error error, int status) => TypedResults.Problem(title: error.Code, detail: error.Message, statusCode: status);
}
