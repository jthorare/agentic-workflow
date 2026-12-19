using Aw.Kernel.Services;
using Aw.Sindri.Features.LinearIssues;

namespace Aw.Sindri.Host.Endpoints;

/// <summary>
/// GET /sindri/linear/projects/{project} (#5489; query): one project as Linear has it now, for the values 'sindri linear project edit' opens with. The owner's only: every other caller is 403 SND-AUTH-002 before anything is read,
/// because the answer is Linear's own name and description, not the cleaned copy Sindri stores. So there is no fenced form of it.
/// </summary>
internal static class GetLiveLinearProjectEndpoint
{
    internal static RouteGroupBuilder MapGetLiveLinearProject(this RouteGroupBuilder group)
    {
        _ = group.MapGet("/linear/projects/{project}", static async (string project, IService<GetLiveLinearProjectRequest, LinearProjectWriteView> service, CancellationToken ct)
            => (await service.Handle(new GetLiveLinearProjectRequest(project), ct).ConfigureAwait(false)).ToHttpResult());
        return group;
    }
}
