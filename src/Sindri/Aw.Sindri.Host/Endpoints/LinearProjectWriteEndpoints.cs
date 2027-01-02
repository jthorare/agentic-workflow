using System.Globalization;
using System.Text.Json;
using Aw.Kernel.Services;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Features.LinearIssues;
using Microsoft.AspNetCore.Http.HttpResults;

namespace Aw.Sindri.Host.Endpoints;

/// <summary>
/// The Linear project writes (boards spec D5, #4980; commands, a person or an agent session): POST /sindri/linear/projects (201), POST /sindri/linear/projects/{project}/change and POST /sindri/linear/projects/{project}/updates. Each binds, calls one service and
/// maps the result. An edit whose opened value Linear changed since is 409 SND-LINEAR-409 with the differing fields and Linear's project, and nothing was sent.
/// A session has no name or description of Linear's: it opens with their hashes, its answers carry hashes in place of the text, and a 409 shows it the cleaned copy, fenced (#5489). A new or changed name or description, or an update's body, that holds the fence is refused, and a posted update's text comes back fenced.
/// </summary>
internal static class LinearProjectWriteEndpoints
{
    internal static RouteGroupBuilder MapLinearProjectWrites(this RouteGroupBuilder group)
    {
        _ = group.MapPost("/linear/projects", static async Task<IResult> (CreateLinearProjectRequest request, IService<CreateLinearProjectRequest, CreateLinearProjectResponse> service, ICallerContextAccessor callers, ILinearIssueFencing fencing, CancellationToken ct) =>
        {
            var refused = callers.Current?.Class == CallerClass.Session ? fencing.NewProject(request.Name, request.Description) : null;
            var created = refused is null ? await service.Handle(request, ct).ConfigureAwait(false) : refused;
            return created.IsError ? created.ToHttpResult() : TypedResults.Created("/sindri/projects/" + Uri.EscapeDataString(created.Value.Project.Project), created.Value);
        })
            .WithContract<Contracts.Linear.Http.CreateLinearProjectRequest, Contracts.Linear.Http.CreateLinearProjectResponse>();
        MapChange(group);
        MapUpdate(group);
        return group;
    }

    private static void MapChange(RouteGroupBuilder group) =>
        _ = group.MapPost("/linear/projects/{project}/change", static async Task<IResult> (string project, ChangeLinearProjectBody body, IService<ChangeLinearProjectRequest, LinearProjectChangeResult> service, ICallerContextAccessor callers, ILinearIssueFencing fencing, HttpContext http, CancellationToken ct) =>
        {
            var session = callers.Current?.Class == CallerClass.Session;
            var sent = session ? fencing.Sent(body) : body;
            if (sent.IsError)
            {
                return sent.ToHttpResult();
            }

            var result = await service.Handle(sent.Value.ToRequest(project), ct).ConfigureAwait(false);
            return result.IsError ? result.ToHttpResult()
                : result.Value.Conflict is { } conflict ? Conflict(conflict, session ? fencing.Conflict(conflict) : Plain(conflict, http.RequestServices.GetRequiredService<JsonSerializerOptions>()))
                : TypedResults.Ok(result.Value.Applied);
        });

    private static void MapUpdate(RouteGroupBuilder group) =>
        _ = group.MapPost("/linear/projects/{project}/updates", static async Task<IResult> (string project, PostLinearProjectUpdateBody body, IService<PostLinearProjectUpdateRequest, PostLinearProjectUpdateResponse> service, ICallerContextAccessor callers, ILinearIssueFencing fencing, CancellationToken ct) =>
        {
            var session = callers.Current?.Class == CallerClass.Session;
            var sent = session ? fencing.Sent(body) : body;
            if (sent.IsError)
            {
                return sent.ToHttpResult();
            }

            var posted = await service.Handle(sent.Value.ToRequest(project), ct).ConfigureAwait(false);
            return !posted.IsError && session ? fencing.Updated(posted.Value) : posted.ToHttpResult();
        })
            .WithContract<Contracts.Linear.Http.PostLinearProjectUpdateResponse>();

    /// <remarks>The options come from the request's services, not SindriJsonContext, so Endpoints never depends on the host namespace (ARCH-CYCLE-001).</remarks>
    private static (JsonElement Fields, JsonElement Project) Plain(LinearProjectChangeConflict conflict, JsonSerializerOptions json) => (
        JsonSerializer.SerializeToElement((LinearFieldConflict[])[.. conflict.Fields], json.GetTypeInfo(typeof(LinearFieldConflict[]))),
        JsonSerializer.SerializeToElement(conflict.Project, json.GetTypeInfo(typeof(LinearProjectWriteView))));

    private static ProblemHttpResult Conflict(LinearProjectChangeConflict conflict, (JsonElement Fields, JsonElement Project) members) => TypedResults.Problem(
        title: "SND-LINEAR-409",
        detail: $"the project changed in Linear at {conflict.Project.UpdatedAt.UtcDateTime.ToString("HH:mm", CultureInfo.InvariantCulture)}; nothing was sent (fix: review the fields below, then save yours anyway or take Linear's)",
        statusCode: StatusCodes.Status409Conflict,
        extensions: new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            ["changedAt"] = conflict.Project.UpdatedAt.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.fffffff'Z'", CultureInfo.InvariantCulture),
            ["fields"] = members.Fields,
            ["project"] = members.Project,
        });
}
