using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using ModelContextProtocol.Protocol;

namespace Aw.Sindri.Host.Mcp;

/// <summary>workflow_call (issue 6774): one call that runs a workflow as a tool.</summary>
[SuppressMessage("Design", "MA0182", Justification = "Listed in the next commit")]
internal static class WorkflowCallTool
{
    /// <summary>Runs the tool.</summary>
    /// <param name="services">The request's services.</param>
    /// <param name="arguments">The call's arguments.</param>
    /// <param name="ct">Cancels the wait, never the run.</param>
    /// <returns>The tool result.</returns>
    internal static ValueTask<CallToolResult> Call(IServiceProvider services, IDictionary<string, JsonElement>? arguments, CancellationToken ct) => throw new NotSupportedException();
}
