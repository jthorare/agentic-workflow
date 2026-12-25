using System.Globalization;
using System.Text.Json;
using Aw.Kernel.Services;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Features.LinearIssues;
using Microsoft.AspNetCore.Http.HttpResults;

namespace Aw.Sindri.Host.Endpoints;

/// <summary>
/// POST /sindri/linear/issues/{key}/change (Linear hub spec 2026-11-04 §3, §5.3, D6; command, a person or an agent session): edits a stored Linear issue. 200 is the edit with the re-read issue; a field Linear changed since the sheet opened is
/// 409 SND-LINEAR-409 with the differing fields and Linear's issue, and nothing was sent; the detail says when nobody changed Linear and the opened text is a copy that left something out (#6175). The 409's members are written as they are, not cleaned like an error's extensions: they carry the issue's own text. Every other ending is an error.
/// A session's 200 and 409 have the issue's Linear text inside the untrusted fence, as its GET does (#4980); a person's are plain. In a session's 409 the title and the description are cleaned as the stored copy is, and 'shortened' names those with less than Linear's text (#6602). A session may send an opened value back fenced, as it read it: it is compared as the text inside (#5340). A new title or description that holds the fence is refused (SND-CLI-003).
/// </summary>
internal static class ChangeLinearIssueEndpoint
{
    internal static RouteGroupBuilder MapChangeLinearIssue(this RouteGroupBuilder group)
    {
        _ = group.MapPost("/linear/issues/{key}/change", static async Task<IResult> (string key, ChangeLinearIssueBody body, IService<ChangeLinearIssueRequest, LinearChangeResult> service, ICallerContextAccessor callers, ILinearIssueFencing fencing, HttpContext http, CancellationToken ct) =>
        {
            var fenced = callers.Current?.Class == CallerClass.Session;
            var sent = fenced ? fencing.Sent(body) : body;
            if (sent.IsError)
            {
                return sent.ToHttpResult();
            }

            var result = await service.Handle(sent.Value.ToRequest(key) with { Cleaned = fenced }, ct).ConfigureAwait(false);
            return result.IsError ? result.ToHttpResult()
                : result.Value.Conflict is { } conflict ? Conflict(conflict, fenced ? fencing.Conflict(conflict) : Plain(conflict, http.RequestServices.GetRequiredService<JsonSerializerOptions>()))
                : fenced && result.Value.Applied is { } applied ? fencing.Changed(applied)
                : TypedResults.Ok(result.Value.Applied);
        });
        return group;
    }

    /// <remarks>The options come from the request's services, not SindriJsonContext, so Endpoints never depends on the host namespace (ARCH-CYCLE-001).</remarks>
    private static (JsonElement Fields, JsonElement Issue) Plain(LinearChangeConflict conflict, JsonSerializerOptions json) => (
        JsonSerializer.SerializeToElement((LinearFieldConflict[])[.. conflict.Fields], json.GetTypeInfo(typeof(LinearFieldConflict[]))),
        JsonSerializer.SerializeToElement(conflict.Issue, json.GetTypeInfo(typeof(GetLinearIssueResponse))));

    private static string Detail(LinearChangeConflict conflict) =>
        conflict.Shortened is { } shortened ? $"{conflict.Issue.Key}: nothing was sent; the {shortened} shown here is Sindri's copy, which leaves out some of Linear's text (fix: edit it in Linear)"
        : conflict.LeftOut is { } fields
        ? $"{conflict.Issue.Key}: Linear's {fields} {(fields.Contains(" and ", StringComparison.Ordinal) ? "hold" : "holds")} more than the text you edited (Sindri's copy leaves out link addresses, images, hidden text and secrets), so sending it would delete that; nothing was sent (fix: start from Linear's text in the fields below, then send with it as the opened value)"
        : $"{conflict.Issue.Key} changed in Linear at {conflict.ChangedAt.UtcDateTime.ToString("HH:mm", CultureInfo.InvariantCulture)}; nothing was sent (fix: review the fields below, then save yours anyway or take Linear's)";

    // why: 'leftOut' is written only when it says something, so every other 409 is as before
    private static ProblemHttpResult Conflict(LinearChangeConflict conflict, (JsonElement Fields, JsonElement Issue) linear)
    {
        var members = new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            ["changedAt"] = conflict.ChangedAt.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.fffffff'Z'", CultureInfo.InvariantCulture),
            ["fields"] = linear.Fields,
            ["issue"] = linear.Issue,
        };
        if (conflict.LeftOut is { } left)
        {
            members["leftOut"] = left;
        }

        if (conflict.Shortened is { } shortened)
        {
            members["shortened"] = shortened;
        }

        return TypedResults.Problem(title: "SND-LINEAR-409", detail: Detail(conflict), statusCode: StatusCodes.Status409Conflict, extensions: members);
    }
}
