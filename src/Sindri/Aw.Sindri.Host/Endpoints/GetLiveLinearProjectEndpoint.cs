using Aw.Kernel.Services;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Features.LinearIssues;

namespace Aw.Sindri.Host.Endpoints;

/// <summary>
/// GET /sindri/linear/projects/{project} (#5489; query): one project as Linear has it now, for the values 'sindri linear project edit' opens with. A person gets Linear's own name and description, not the cleaned copy Sindri stores,
/// inside the untrusted fence when they send fence=1. A session gets null for the name, the description and the url, and a SHA-256 of the name and of the description, which the change route compares.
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
        _ = group.MapGet("/linear/milestones/{milestone}", static async Task<IResult> (string milestone, string? fence, IService<GetLinearMilestoneRequest, LinearMilestoneResponse> service, ICallerContextAccessor callers, ILinearIssueFencing fencing, CancellationToken ct) =>
        {
            var read = await service.Handle(new GetLinearMilestoneRequest(milestone), ct).ConfigureAwait(false);
            return !read.IsError && (callers.Current?.Class == CallerClass.Session || TodoWire.Piped(fence)) ? fencing.Milestone(read.Value) : read.ToHttpResult();
        });
        return group;
    }
}
