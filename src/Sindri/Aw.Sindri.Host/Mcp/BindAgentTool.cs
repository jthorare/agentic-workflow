using System.Text.Json;
using System.Text.Json.Nodes;
using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Features.BindAgent;
using ModelContextProtocol.Protocol;

namespace Aw.Sindri.Host.Mcp;

/// <summary>
/// agent_bind (boards spec D6): the calling session ties itself to an issue, a PR or a board card, one call to the service 'POST /sindri/agents/bind' calls. Self-only: the tool has no session argument, so a session can bind only itself.
/// A session Sindri launched is known by its launch; any other passes the REX_BLOCK of its own environment.
/// </summary>
internal static class BindAgentTool
{
    /// <summary>agent_bind's name.</summary>
    internal const string Name = "agent_bind";

    /// <summary>The tool's definition.</summary>
    internal static Tool Tool { get; } = new()
    {
        Name = Name,
        Description = "Tie this session to what it works on, so its card on the board shows it: a tracker issue, a PR or a board card (give at least one; one left out keeps the old link). "
            + "It binds only the calling session. In a session Sindri did not start, pass rexBlock: the REX_BLOCK of your own environment.",
        InputSchema = ContextTools.Schema(new JsonObject
        {
            ["issue"] = ContextTools.Property("string", "A tracker issue key, e.g. AW-4916 or GH-5430"),
            ["pr"] = ContextTools.Property("string", "A PR as owner/name#number, e.g. jthorare/agentic-workflow#4916"),
            ["card"] = ContextTools.Property("string", "A board card id"),
            ["rexBlock"] = ContextTools.Property("string", "The REX_BLOCK of your own environment; needed only when Sindri did not start this session"),
            ["title"] = ContextTools.Property("string", "Optional issue title when auto-creating a board card for a GitHub or non-Linear issue"),
        }),
        Annotations = new ToolAnnotations { ReadOnlyHint = false, DestructiveHint = false, IdempotentHint = true, OpenWorldHint = false },
    };

    /// <summary>Runs agent_bind.</summary>
    /// <param name="services">The request's services.</param>
    /// <param name="arguments">The call's arguments.</param>
    /// <param name="ct">Cancels the call.</param>
    /// <returns>The tool result.</returns>
    internal static async ValueTask<CallToolResult> Call(IServiceProvider services, IDictionary<string, JsonElement>? arguments, CancellationToken ct)
    {
        var refused = McpArguments.Only(Name, arguments, "issue", "pr", "card", "rexBlock", "title");
        var issue = McpArguments.OptionalString(Name, arguments, "issue");
        var pr = McpArguments.OptionalString(Name, arguments, "pr");
        var card = McpArguments.OptionalString(Name, arguments, "card");
        var block = McpArguments.OptionalString(Name, arguments, "rexBlock");
        var title = McpArguments.OptionalString(Name, arguments, "title");
        if ((refused ?? Failed(issue) ?? Failed(pr) ?? Failed(card) ?? Failed(block) ?? Failed(title)) is { } error)
        {
            return McpResults.Failure(services, error);
        }

        var answer = await services.GetRequiredService<IService<BindAgentRequest, BindAgentResponse>>().Handle(new BindAgentRequest(issue.Value, pr.Value, card.Value, block.Value, title.Value), ct).ConfigureAwait(false);
        return McpResults.From(services, answer, static a => $"bound {a.Session} to {string.Join(", ", new[] { a.Issue, a.Pr, a.Card }.OfType<string>())}");
    }

    private static Error? Failed<T>(Result<T> result) => result.IsError ? result.Error : null;
}
