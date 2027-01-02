using System.Text.Json;
using Aw.Sindri.Core.Text;
using Aw.Sindri.Features.GetSession;
using Aw.Sindri.Features.ListSessions;
using Aw.Sindri.Host.Endpoints;

namespace Aw.Sindri.Host.Mcp;

/// <summary>The session routes' fencing: the whole answer through <see cref="McpFencing"/> with <see cref="FencePlan.Sessions"/> or <see cref="FencePlan.Session"/>.</summary>
/// <param name="json">The host's JSON options.</param>
internal sealed class SessionFencing(JsonSerializerOptions json) : ISessionFencing
{
    public IResult List(SessionList list) => McpFencing.JsonResult(list, json, FencePlan.Sessions);

    public IResult One(SessionView view) => McpFencing.JsonResult(view, json, FencePlan.Session);
}
