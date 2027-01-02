using System.Text.Json;
using Aw.Sindri.Core.Text;
using Aw.Sindri.Host.Endpoints;

namespace Aw.Sindri.Host.Mcp;

/// <summary>The workshop answers' fencing (<see cref="McpFencing"/>): what the app printed, and the sentence that says why a run ended.</summary>
/// <param name="json">The host's JSON options.</param>
internal sealed class WorkshopFencing(JsonSerializerOptions json) : IWorkshopFencing
{
    private static readonly FencePlan _plan = new("sindri:workshop", [new("steps[].lines[]"), new("detail"), new("runs[].steps[].lines[]"), new("runs[].detail"), new("entries[].method"), new("entries[].path"), new("entries[].handlerFile"), new("entries[].handlerFunction"), new("entries[].sqlQueries[]")]);

    public IResult Fenced<T>(T answer) => McpFencing.JsonResult(answer, json, _plan);
}
