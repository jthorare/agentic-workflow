using Aw.Kernel.Services;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Features.LinearIssues;

namespace Aw.Sindri.Host.Endpoints;

/// <summary>
/// Linear triage queue and on-call auto-triage endpoints (#5249):
/// GET /sindri/linear/triage (fenced for sessions, plain for human),
/// POST /sindri/linear/triage/{key}/act (LinearClientId idempotency),
/// POST /sindri/linear/triage/on-call (a toggle).
/// </summary>
internal static class LinearTriageEndpoints
{
    internal static RouteGroupBuilder MapGetLinearTriage(this RouteGroupBuilder group)
    {
        _ = group.MapGet("/linear/triage", static async Task<IResult> (
            IService<GetLinearTriageRequest, GetLinearTriageResponse> service,
            ICallerContextAccessor callers,
            ILinearIssueFencing fencing,
            CancellationToken ct) =>
        {
            var queue = await service.Handle(new GetLinearTriageRequest(), ct).ConfigureAwait(false);
            return queue.IsError || callers.Current?.Class != CallerClass.Session ? queue.ToHttpResult() : fencing.Triage(queue.Value);
        })
            .WithContract<Contracts.Linear.LinearTriageQueue>();
        return group;
    }

    internal static RouteGroupBuilder MapLinearTriageWrites(this RouteGroupBuilder group)
    {
        _ = group.MapPost("/linear/triage/{key}/act", static async Task<IResult> (
            string key,
            ActLinearTriageBody body,
            IService<ActLinearTriageRequest, ActLinearTriageResponse> service,
            CancellationToken ct) =>
            (await service.Handle(body.ToRequest(key), ct).ConfigureAwait(false)).ToHttpResult())
            .WithContract<Contracts.Linear.LinearTriageActBody, Contracts.Linear.LinearTriageActResult>();

        _ = group.MapPost("/linear/triage/on-call", static async Task<IResult> (
            SetLinearTriageOnCallBody body,
            IService<SetLinearTriageOnCallRequest, SetLinearTriageOnCallResponse> service,
            CancellationToken ct) =>
            (await service.Handle(body.ToRequest(), ct).ConfigureAwait(false)).ToHttpResult())
            .WithContract<Contracts.Linear.LinearTriageOnCallBody, Contracts.Linear.LinearTriageOnCallResult>();

        return group;
    }
}
