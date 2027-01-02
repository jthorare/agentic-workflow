using Aw.Kernel.Services;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.ModelPicks;
using Aw.Sindri.Features.PickSessionModel;

namespace Aw.Sindri.Host.Endpoints;

/// <summary>
/// POST and DELETE /sindri/sessions/{provider}/{id}/model-pick (issue 5696): pick the agent and model of a workflow step's next turn, and
/// take the pick back. The owner only; the services refuse everyone else.
/// </summary>
internal static class ModelPickEndpoints
{
    internal static RouteGroupBuilder MapModelPick(this RouteGroupBuilder group)
    {
        _ = group.MapPost("/sessions/{provider}/{id}/model-pick", static async Task<IResult> (string provider, string id, ModelPickBody body,
            IService<PickSessionModelRequest, SessionModelPick> service, CancellationToken ct) =>
        {
            var session = SessionRoute.Ref(provider, id);
            if (session.IsError)
            {
                return session.ToHttpResult();
            }

            if (!AgentId.TryFrom(body.Agent, out var agent))
            {
                return HttpResults.Problem(Core.SindriErrors.InvalidInput.With("agent is an agent id, for example claude-code"));
            }

            var pick = new PickSessionModelRequest(session.Value, agent, string.IsNullOrEmpty(body.Model) ? null : body.Model);
            return (await service.Handle(pick, ct).ConfigureAwait(false)).ToHttpResult();
        })
            .WithContract<Contracts.Sessions.ModelPickView, Contracts.Sessions.SessionModelPickView>();
        _ = group.MapDelete("/sessions/{provider}/{id}/model-pick", static async Task<IResult> (string provider, string id,
            IService<CancelModelPickRequest, SessionModelPick> service, CancellationToken ct) =>
        {
            var session = SessionRoute.Ref(provider, id);
            return session.IsError
                ? session.ToHttpResult()
                : (await service.Handle(new CancelModelPickRequest(session.Value), ct).ConfigureAwait(false)).ToHttpResult();
        })
            .WithContract<Contracts.Sessions.SessionModelPickView>();
        return group;
    }

    internal sealed record ModelPickBody(string Agent, string? Model = null);
}
