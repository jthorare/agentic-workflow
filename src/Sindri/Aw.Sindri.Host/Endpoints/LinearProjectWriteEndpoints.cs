using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Aw.Kernel.Json;
using Aw.Kernel.Services;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Features.LinearIssues;
using Microsoft.AspNetCore.Http.HttpResults;

namespace Aw.Sindri.Host.Endpoints;

/// <summary>
/// The Linear project writes (boards spec D5, #4980; commands, owner only): POST /sindri/linear/projects (201), POST /sindri/linear/projects/{project}/change and POST /sindri/linear/projects/{project}/updates. Each binds, calls one service and
/// maps the result. An edit whose opened value Linear changed since is 409 SND-LINEAR-409 with the differing fields and Linear's project, and nothing was sent.
/// A session gets Linear's name and description inside the untrusted fence in every answer here, and may send an opened value back fenced, as it read it: it is compared as the text inside.
/// </summary>
internal static class LinearProjectWriteEndpoints
{
    internal static RouteGroupBuilder MapLinearProjectWrites(this RouteGroupBuilder group)
    {
        _ = group.MapPost("/linear/projects", static async Task<IResult> (CreateLinearProjectRequest request, IService<CreateLinearProjectRequest, CreateLinearProjectResponse> service, HttpContext http, CancellationToken ct) =>
        {
            var created = await service.Handle(request, ct).ConfigureAwait(false);
            if (created.IsError)
            {
                return created.ToHttpResult();
            }

            var location = "/sindri/projects/" + Uri.EscapeDataString(created.Value.Project.Project);
            return Fence(http) is { } fencing
                ? TypedResults.Created(location, WithFenced(created.Value, fencing.Project(created.Value.Project), http))
                : TypedResults.Created(location, created.Value);
        });
        _ = group.MapPost("/linear/projects/{project}/change", static async Task<IResult> (string project, ChangeLinearProjectBody body, IService<ChangeLinearProjectRequest, LinearProjectChangeResult> service, HttpContext http, CancellationToken ct) =>
        {
            var fencing = Fence(http);
            var result = await service.Handle((fencing?.Opened(body) ?? body).ToRequest(project), ct).ConfigureAwait(false);
            return result.IsError ? result.ToHttpResult()
                : result.Value.Conflict is { } conflict ? Conflict(conflict, fencing, http.RequestServices.GetRequiredService<JsonSerializerOptions>())
                : fencing is null ? TypedResults.Ok(result.Value.Applied)
                : TypedResults.Ok(WithFenced(result.Value.Applied!, fencing.Project(result.Value.Applied!.Project), http));
        });
        _ = group.MapPost("/linear/projects/{project}/updates", static async (string project, PostLinearProjectUpdateBody body, IService<PostLinearProjectUpdateRequest, PostLinearProjectUpdateResponse> service, CancellationToken ct)
            => (await service.Handle(body.ToRequest(project), ct).ConfigureAwait(false)).ToHttpResult());
        return group;
    }

    // The session's fence, or null for a person, who reads Linear's text plain.
    private static ILinearProjectFencing? Fence(HttpContext http) =>
        http.RequestServices.GetRequiredService<ICallerContextAccessor>().Current?.Class == CallerClass.Session ? http.RequestServices.GetRequiredService<ILinearProjectFencing>() : null;

    // The answer with its 'project' member replaced by the fenced one.
    private static JsonElement WithFenced<T>(T answer, JsonElement project, HttpContext http)
    {
        var json = http.RequestServices.GetRequiredService<JsonSerializerOptions>();
        using var document = JsonDocument.Parse(AwJson.Serialize(answer, json));
        var node = JsonObject.Create(document.RootElement)!;
        node["project"] = JsonObject.Create(project);
        return JsonSerializer.SerializeToElement(node, json.GetTypeInfo(typeof(JsonObject)));
    }

    /// <remarks>The options come from the request's services, not SindriJsonContext, so Endpoints never depends on the host namespace (ARCH-CYCLE-001).</remarks>
    private static ProblemHttpResult Conflict(LinearProjectChangeConflict conflict, ILinearProjectFencing? fencing, JsonSerializerOptions json) => TypedResults.Problem(
        title: "SND-LINEAR-409",
        detail: $"the project changed in Linear at {conflict.Project.UpdatedAt.UtcDateTime.ToString("HH:mm", CultureInfo.InvariantCulture)}; nothing was sent (fix: review the fields below, then save yours anyway or take Linear's)",
        statusCode: StatusCodes.Status409Conflict,
        extensions: new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            ["changedAt"] = conflict.Project.UpdatedAt.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.fffffff'Z'", CultureInfo.InvariantCulture),
            ["fields"] = JsonSerializer.SerializeToElement(fencing?.Fields(conflict.Fields) ?? [.. conflict.Fields], json.GetTypeInfo(typeof(LinearFieldConflict[]))),
            ["project"] = fencing?.Project(conflict.Project) ?? JsonSerializer.SerializeToElement(conflict.Project, json.GetTypeInfo(typeof(LinearProjectWriteView))),
        });
}
