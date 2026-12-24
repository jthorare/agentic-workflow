using Aw.Kernel.Services;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Features.LinearIssues;

namespace Aw.Sindri.Host.Endpoints;

/// <summary>
/// GET /sindri/linear/projects/{project} (#5489; query): one project as Linear has it now, for the values 'sindri linear project edit' opens with. A person gets Linear's own name and description, not the cleaned copy Sindri stores;
/// a session, and any caller that sends fence=1, gets them inside the untrusted fence, and the change route compares the text inside.
/// </summary>
internal static class GetLiveLinearProjectEndpoint
{
    internal static RouteGroupBuilder MapGetLiveLinearProject(this RouteGroupBuilder group)
    {
        _ = group.MapGet("/linear/projects/{project}", static async Task<IResult> (string project, string? fence, IService<GetLiveLinearProjectRequest, LinearProjectWriteView> service, ICallerContextAccessor callers, ILinearIssueFencing fencing, CancellationToken ct) =>
        {
            var live = await service.Handle(new GetLiveLinearProjectRequest(project), ct).ConfigureAwait(false);
            return !live.IsError && (callers.Current?.Class == CallerClass.Session || TodoWire.Piped(fence)) ? fencing.Project(live.Value) : live.ToHttpResult();
        });
        return group;
    }
}
