using Aw.Kernel.Services;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Features.LinearIssues;

namespace Aw.Sindri.Host.Endpoints;

/// <summary>The Linear hub's comment and create writes (Linear hub spec §5.2, §5.3): POST /sindri/linear/issues/{key}/comments and POST /sindri/linear/issues (201). Each binds, calls one service and maps the result; a session's answer has its Linear text inside the untrusted fence, as its reads do (#4980).</summary>
internal static class LinearCommentCreateEndpoints
{
    internal static RouteGroupBuilder MapLinearCommentCreate(this RouteGroupBuilder group)
    {
        _ = group.MapPost("/linear/issues/{key}/comments", static async Task<IResult> (string key, CommentLinearIssueBody body, IService<CommentLinearIssueRequest, CommentLinearIssueResponse> service, ICallerContextAccessor callers, ILinearIssueFencing fencing, CancellationToken ct) =>
        {
            var posted = await service.Handle(body.ToRequest(key), ct).ConfigureAwait(false);
            return !posted.IsError && callers.Current?.Class == CallerClass.Session ? fencing.Commented(posted.Value) : posted.ToHttpResult();
        })
            .WithContract<Contracts.Linear.LinearCommentBody, Contracts.Linear.LinearCommentPosted>();
        _ = group.MapPost("/linear/issues", static async Task<IResult> (CreateLinearIssueRequest request, IService<CreateLinearIssueRequest, CreateLinearIssueResponse> service, ICallerContextAccessor callers, ILinearIssueFencing fencing, CancellationToken ct) =>
        {
            var created = await service.Handle(request, ct).ConfigureAwait(false);
            if (created.IsError)
            {
                return created.ToHttpResult();
            }

            var location = "/sindri/linear/issues/" + created.Value.Issue.Key;
            return callers.Current?.Class == CallerClass.Session
                ? fencing.Created(created.Value, location)
                : TypedResults.Created(location, created.Value);
        })
            .WithContract<Contracts.Linear.LinearCreateBody, Contracts.Linear.LinearCreated>();
        return group;
    }
}
