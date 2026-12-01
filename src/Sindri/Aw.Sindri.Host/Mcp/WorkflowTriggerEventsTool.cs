using System.Text.Json;
using System.Text.Json.Nodes;
using ModelContextProtocol.Protocol;

namespace Aw.Sindri.Host.Mcp;

/// <summary>workflow_trigger_events: the last events of a kind the trigger step saw, newest first, with whether a filter would take each (#3032). Stub (red): built in the next commit.</summary>
internal static class WorkflowTriggerEventsTool
{
    /// <summary>workflow_trigger_events' name.</summary>
    internal const string Name = "workflow_trigger_events";

    /// <summary>The tool's definition.</summary>
    internal static Tool Tool { get; } = new()
    {
        Name = Name,
        Description = "stub",
        InputSchema = ContextTools.Schema(new JsonObject(), required: []),
    };

    /// <summary>Runs workflow_trigger_events.</summary>
    /// <param name="services">The request's services.</param>
    /// <param name="arguments">The call's arguments.</param>
    /// <param name="ct">Cancels the call.</param>
    /// <returns>The tool result.</returns>
    internal static ValueTask<CallToolResult> Call(IServiceProvider services, IDictionary<string, JsonElement>? arguments, CancellationToken ct) =>
        throw new NotSupportedException("workflow_trigger_events is not built yet");
}
