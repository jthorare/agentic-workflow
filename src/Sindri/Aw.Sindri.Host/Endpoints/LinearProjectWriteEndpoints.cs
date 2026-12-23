using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Aw.Kernel;
using Aw.Kernel.Json;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Features.LinearIssues;
using Microsoft.AspNetCore.Http.HttpResults;

namespace Aw.Sindri.Host.Endpoints;

/// <summary>
/// The Linear project writes (boards spec D5, #4980; commands, owner only): POST /sindri/linear/projects (201), POST /sindri/linear/projects/{project}/change and POST /sindri/linear/projects/{project}/updates. Each binds, calls one service and
/// maps the result. An edit whose opened value Linear changed since is 409 SND-LINEAR-409 with the differing fields and Linear's project, and nothing was sent.
/// A session, or a caller that sends fence=1, gets Linear's name and description inside the untrusted fence in every answer here, and may send a value back fenced, as it read it: the text inside is what is compared and written.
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
        _ = group.MapPost("/linear/projects", static async Task<IResult> (CreateLinearProjectRequest request, string? fence, IService<CreateLinearProjectRequest, CreateLinearProjectResponse> service, HttpContext http, CancellationToken ct) =>
        {
            var fencing = Fence(http, fence);
            var plain = fencing is null ? request : fencing.Unfenced(request);
            if (plain is null)
            {
                return ((Result<CreateLinearProjectResponse>)Marking()).ToHttpResult();
            }

            var created = await service.Handle(plain, ct).ConfigureAwait(false);
            if (created.IsError)
            {
                return created.ToHttpResult();
            }

            var location = "/sindri/projects/" + Uri.EscapeDataString(created.Value.Project.Project);
            return fencing is null ? TypedResults.Created(location, created.Value) : TypedResults.Created(location, WithFenced(created.Value, fencing.Project(created.Value.Project), http));
        });

    private static void MapChange(RouteGroupBuilder group) =>
        _ = group.MapPost("/linear/projects/{project}/change", static async Task<IResult> (string project, ChangeLinearProjectBody body, string? fence, IService<ChangeLinearProjectRequest, LinearProjectChangeResult> service, HttpContext http, CancellationToken ct) =>
        {
            var fencing = Fence(http, fence);
            var plain = fencing is null ? body : fencing.Unfenced(body);
            if (plain is null)
            {
                return ((Result<LinearProjectChangeResult>)Marking()).ToHttpResult();
            }

            var result = await service.Handle(plain.ToRequest(project), ct).ConfigureAwait(false);
            return result.IsError ? result.ToHttpResult()
                : result.Value.Conflict is { } conflict ? Conflict(conflict, fencing, http.RequestServices.GetRequiredService<JsonSerializerOptions>())
                : fencing is null ? TypedResults.Ok(result.Value.Applied)
                : TypedResults.Ok(Fenced(result.Value, fencing, http));
        });

    // why: only reached with no error and no conflict, and then the change was applied
    private static JsonElement Fenced(LinearProjectChangeResult result, ILinearProjectFencing fencing, HttpContext http) =>
        WithFenced(result.Applied!, fencing.Project(result.Applied!.Project), http);

    // The fence, or null for a person who didn't ask for it and reads Linear's text plain.
    private static ILinearProjectFencing? Fence(HttpContext http, string? fence) =>
        TodoEndpoints.Fenced(http.RequestServices.GetRequiredService<ICallerContextAccessor>(), fence) ? http.RequestServices.GetRequiredService<ILinearProjectFencing>() : null;

    private static Error Marking() =>
        SindriErrors.InvalidInput.With("a value holds the '<untrusted …>' marking around or beside other text, and Linear would get the marking (fix: send the text itself)");

    // The answer with its 'project' member replaced by the fenced one.
    private static JsonElement WithFenced<T>(T answer, JsonElement project, HttpContext http)
    {
        var json = http.RequestServices.GetRequiredService<JsonSerializerOptions>();
        using var document = JsonDocument.Parse(AwJson.Serialize(answer, json));
        // why: an answer record always serializes to an object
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
