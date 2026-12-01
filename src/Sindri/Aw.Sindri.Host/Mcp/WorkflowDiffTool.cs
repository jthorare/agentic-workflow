using System.Text.Json;
using Aw.Sindri.Core;
using ModelContextProtocol.Protocol;

namespace Aw.Sindri.Host.Mcp;

/// <summary>workflow_diff (#2977): what changes from one saved revision of a workflow to another, one call to the service GET /sindri/workflows/{slug}/diff calls.</summary>
internal static class WorkflowDiffTool
{
    /// <summary>workflow_diff's name.</summary>
    internal const string Name = "workflow_diff";

    /// <summary>The tool's definition.</summary>
    internal static Tool Tool { get; } = new() { Name = Name, Description = "red: the stub" };

    /// <summary>Runs workflow_diff.</summary>
    /// <param name="services">The request's services.</param>
    /// <param name="arguments">The call's arguments.</param>
    /// <param name="ct">Cancels the call.</param>
    /// <returns>The tool result.</returns>
    internal static ValueTask<CallToolResult> Call(IServiceProvider services, IDictionary<string, JsonElement>? arguments, CancellationToken ct)
    {
        _ = (services, arguments, ct);
        throw new NotSupportedException("red: the stub");
    }
}
