using System.Text.Json;
using Aw.Sindri.Core;
using ModelContextProtocol.Protocol;

namespace Aw.Sindri.Host.Mcp;

/// <summary>
/// The Home write tools (#3031): home_row_done and home_row_undo, each one call to the MarkHomeRowDone service the POST /sindri/home/rows/{id}/done and /undo routes call.
/// Done and Undo are the owner's: the service refuses a launched session with SND-AUTH-002, so the tools answer a session the same way.
/// </summary>
internal static class HomeTools
{
    /// <summary>home_row_done's name.</summary>
    internal const string Done = "home_row_done";

    /// <summary>home_row_undo's name.</summary>
    internal const string Undo = "home_row_undo";

    /// <summary>The two tools.</summary>
    internal static IReadOnlyList<Tool> All { get; } = [];

    /// <summary>Runs the Home write tool named <paramref name="tool"/>.</summary>
    /// <param name="tool">The tool's name.</param>
    /// <param name="services">The request's services.</param>
    /// <param name="arguments">The call's arguments.</param>
    /// <param name="ct">Cancels the call.</param>
    /// <returns>The tool result.</returns>
    internal static ValueTask<CallToolResult> Call(string tool, IServiceProvider services, IDictionary<string, JsonElement>? arguments, CancellationToken ct) =>
        ValueTask.FromResult(McpResults.Failure(services, SindriErrors.InvalidInput.With($"{tool} is not built yet")));
}
