using Aw.Kernel.Services;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Features.LinearIssues;

namespace Aw.Sindri.Host.Endpoints;

/// <summary>
/// GET /sindri/linear/projects/{project} (#5489; query): one project as Linear has it now, for the values 'sindri linear project edit' opens with. For a person or an agent session. The answer is Linear's own name and description, not the cleaned copy Sindri stores:
/// a person gets it plain, a session inside the untrusted fence (<see cref="ILinearProjectFencing"/>).
/// </summary>
internal static class GetLiveLinearProjectEndpoint
{
    internal static RouteGroupBuilder MapGetLiveLinearProject(this RouteGroupBuilder group)
    {
        _ = group.MapGet("/linear/projects/{project}", static async Task<IResult> (string project, IService<GetLiveLinearProjectRequest, LinearProjectWriteView> service, ICallerContextAccessor callers, ILinearProjectFencing fencing, CancellationToken ct) =>
        {
            var live = await service.Handle(new GetLiveLinearProjectRequest(project), ct).ConfigureAwait(false);
            return live.IsError || callers.Current?.Class != CallerClass.Session ? live.ToHttpResult() : TypedResults.Ok(fencing.Project(live.Value));
        });
        return group;
    }
}
