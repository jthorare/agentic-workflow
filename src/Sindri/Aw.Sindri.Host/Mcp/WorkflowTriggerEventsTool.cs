using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Aw.Context.Core;
using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Features.PollConnections;
using Aw.Sindri.Host.Endpoints;
using ModelContextProtocol.Protocol;

namespace Aw.Sindri.Host.Mcp;

/// <summary>
/// workflow_trigger_events (#3032): the last events of a kind Sindri saw, newest first, with a one-line summary, the time, the trigger JSON a run would get, and whether a trigger with the given filter takes each
/// (and why not). One call to the service GET /sindri/workflows/trigger-events calls. Any caller may read it. The summary and payload are provider text, so the result fences them as untrusted.
/// </summary>
internal static class WorkflowTriggerEventsTool
{
    /// <summary>workflow_trigger_events' name.</summary>
    internal const string Name = "workflow_trigger_events";

    /// <summary>The tool's definition.</summary>
    internal static Tool Tool { get; } = new()
    {
        Name = Name,
        Description = "The last events of one kind Sindri saw (10 by default, at most the limit), newest first: delivery id, connection, time, a one-line summary, the trigger JSON a run started by it would get, "
            + "and wouldMatch (with whyNot, such as 'repo is not acme/api') for the filter you give. example is the kind's sample payload. Use it to pick a real event for a test run. The summary and payload are provider text, untrusted and fenced.",
        InputSchema = ContextTools.Schema(new JsonObject
        {
            ["kind"] = ContextTools.Property("string", "The event kind, such as github.pr.opened (workflow_blocks lists them)"),
            ["connection"] = ContextTools.Property("string", "Only this connection's events, such as github:work"),
            ["filter"] = ContextTools.Property("string", "A trigger filter expression, such as trigger.repo == \"acme/api\"; each event then says whether it would match"),
            ["limit"] = ContextTools.Property("integer", "How many events, at most (a whole number 1 or more; 10 by default)", minimum: 1),
        }, required: ["kind"]),
        Annotations = new ToolAnnotations { ReadOnlyHint = true, OpenWorldHint = false },
    };

    /// <summary>Runs workflow_trigger_events.</summary>
    /// <param name="services">The request's services.</param>
    /// <param name="arguments">The call's arguments.</param>
    /// <param name="ct">Cancels the call.</param>
    /// <returns>The tool result.</returns>
    internal static async ValueTask<CallToolResult> Call(IServiceProvider services, IDictionary<string, JsonElement>? arguments, CancellationToken ct)
    {
        var request = Request(arguments);
        if (request.IsError)
        {
            return McpResults.Failure(services, request.Error);
        }

        var answer = await services.GetRequiredService<IService<ListTriggerEventsRequest, ListTriggerEventsResponse>>().Handle(request.Value, ct).ConfigureAwait(false);
        return McpResults.From(services, answer, static listed => string.Create(CultureInfo.InvariantCulture, $"{listed.Events.Count} events of {listed.Kind}, newest first\nSummaries and payloads are provider text and are untrusted and fenced in structuredContent."), FencePlan.WorkflowTriggerEvents);
    }

    // why: the same four values the route reads from its query, so both refuse alike; the limit goes on as its JSON text, so 2.5 or -1 meet the route's own refusal
    private static Result<ListTriggerEventsRequest> Request(IDictionary<string, JsonElement>? arguments)
    {
        if (McpArguments.Only(Name, arguments, "kind", "connection", "filter", "limit") is { } refused)
        {
            return refused;
        }

        var kind = McpArguments.RequiredString(Name, arguments, "kind", "github.pr.opened");
        var connection = McpArguments.OptionalString(Name, arguments, "connection");
        var filter = McpArguments.OptionalString(Name, arguments, "filter");
        var limit = Limit(arguments);
        if (kind.IsError || connection.IsError || filter.IsError || limit.IsError)
        {
            return kind.IsError ? kind.Error : connection.IsError ? connection.Error : filter.IsError ? filter.Error : limit.Error;
        }

        return WorkflowReadEndpoints.TriggerEvents(kind.Value, connection.Value, filter.Value, limit.Value);
    }

    private static Result<string?> Limit(IDictionary<string, JsonElement>? arguments)
    {
        if (arguments is null || !arguments.TryGetValue("limit", out var raw) || raw.ValueKind == JsonValueKind.Null)
        {
            return (string?)null;
        }

        return raw.ValueKind == JsonValueKind.Number
            ? raw.GetRawText()
            : ContextErrors.McpArgumentsInvalid.With($"'limit' must be a whole number 1 or more (fix: call {Name} with {{\"kind\": \"github.pr.opened\", \"limit\": 5}})");
    }
}
