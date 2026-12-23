using System.Globalization;
using System.Text.Json;
using Aw.Kernel.Services;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Features.LinearIssues;
using Microsoft.AspNetCore.Http.HttpResults;

namespace Aw.Sindri.Host.Endpoints;

/// <summary>
/// The Linear project writes (boards spec D5, #4980; commands, owner only): POST /sindri/linear/projects (201), POST /sindri/linear/projects/{project}/change and POST /sindri/linear/projects/{project}/updates. Each binds, calls one service and
/// maps the result. An edit whose opened value Linear changed since is 409 SND-LINEAR-409 with the differing fields and Linear's project, and nothing was sent.
/// </summary>
internal static class LinearProjectWriteEndpoints
{
    internal static RouteGroupBuilder MapLinearProjectWrites(this RouteGroupBuilder group)
    {
        MapCreate(group);
        MapChange(group);
        _ = group.MapPost("/linear/projects/{project}/updates", static async (string project, PostLinearProjectUpdateBody body, IService<PostLinearProjectUpdateRequest, PostLinearProjectUpdateResponse> service, CancellationToken ct)
            => (await service.Handle(body.ToRequest(project), ct).ConfigureAwait(false)).ToHttpResult());
        return group;
    }

    private static void MapCreate(RouteGroupBuilder group) =>
        _ = group.MapPost("/linear/projects", static async Task<IResult> (CreateLinearProjectRequest request, string? fence, IService<CreateLinearProjectRequest, CreateLinearProjectResponse> service, ICallerContextAccessor callers, ILinearIssueFencing fencing, CancellationToken ct) =>
        {
            var created = await service.Handle(request, ct).ConfigureAwait(false);
            if (created.IsError)
            {
                return created.ToHttpResult();
            }

            var location = "/sindri/projects/" + Uri.EscapeDataString(created.Value.Project.Project);
            return TodoEndpoints.Fenced(callers, fence) ? fencing.ProjectCreated(created.Value, location) : TypedResults.Created(location, created.Value);
        });

    private static void MapChange(RouteGroupBuilder group) =>
        _ = group.MapPost("/linear/projects/{project}/change", static async Task<IResult> (string project, ChangeLinearProjectBody body, string? fence, IService<ChangeLinearProjectRequest, LinearProjectChangeResult> service, ICallerContextAccessor callers, ILinearIssueFencing fencing, HttpContext http, CancellationToken ct) =>
        {
            var result = await service.Handle(body.ToRequest(project), ct).ConfigureAwait(false);
            if (result.IsError)
            {
                return result.ToHttpResult();
            }

            var fenced = TodoEndpoints.Fenced(callers, fence);
            if (result.Value.Conflict is { } conflict)
            {
                return Conflict(conflict, http.RequestServices.GetRequiredService<JsonSerializerOptions>(), fenced ? fencing.ProjectConflict(conflict) : null);
            }

            return fenced && result.Value.Applied is { } applied ? fencing.ProjectChanged(applied) : TypedResults.Ok(result.Value.Applied);
        });

    /// <remarks>The options come from the request's services, not SindriJsonContext, so Endpoints never depends on the host namespace (ARCH-CYCLE-001).</remarks>
    private static ProblemHttpResult Conflict(LinearProjectChangeConflict conflict, JsonSerializerOptions json, (JsonElement Fields, JsonElement Project)? fenced) => TypedResults.Problem(
        title: "SND-LINEAR-409",
        detail: $"the project changed in Linear at {conflict.Project.UpdatedAt.UtcDateTime.ToString("HH:mm", CultureInfo.InvariantCulture)}; nothing was sent (fix: review the fields below, then save yours anyway or take Linear's)",
        statusCode: StatusCodes.Status409Conflict,
        extensions: new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            ["changedAt"] = conflict.Project.UpdatedAt.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.fffffff'Z'", CultureInfo.InvariantCulture),
            ["fields"] = fenced?.Fields ?? JsonSerializer.SerializeToElement((LinearFieldConflict[])[.. conflict.Fields], json.GetTypeInfo(typeof(LinearFieldConflict[]))),
            ["project"] = fenced?.Project ?? JsonSerializer.SerializeToElement(conflict.Project, json.GetTypeInfo(typeof(LinearProjectWriteView))),
        });
}
