using Aw.Sindri.Contracts.Routes;
using System.Globalization;
using System.Text.Json;
using Aw.Kernel.Services;
using Aw.Sindri.Core.Text;
using Aw.Sindri.Features.WaitForPullRequest;
using ModelContextProtocol.Protocol;

namespace Aw.Sindri.Host.Mcp;

/// <summary>
/// pr_wait (#5511 PR 1): blocks until a pull request's checks finish, it merges or closes, or it needs attention, so an agent session never ends a turn on a bash 'sleep' loop. One call blocks at most 10 minutes
/// (the default is 5); a call that gives up answers timedOut: true and the agent calls again. Read-only: one service call, the same decision the 'pr_wait' workflow block makes.
/// </summary>
internal static class PrWaitTool
{
    /// <summary>The tool's name.</summary>
    internal const string Name = McpToolNames.PrWait;

    /// <summary>The tool.</summary>
    internal static Tool Tool { get; } = new()
    {
        Name = Name,
        Description = "Wait for a pull request instead of polling it with a bash sleep loop. Blocks until the checks on its head finish (until checks_done, the default), pass (checks_pass), it merges (merged), it closes or merges (closed), or it needs attention (attention: checks failed, changes requested, a conflict or open review threads). A merged or closed pull request ends every wait. One call blocks at most 10 minutes; it answers timedOut: true when it gave up, and you call again. Answers state, checks, failing check names, reviewDecision, unresolvedThreads and headSha.",
        InputSchema = ContextTools.Schema(
            new System.Text.Json.Nodes.JsonObject
            {
                ["pr"] = ContextTools.Property("string", "The pull request: 'owner/name#42' or its link"),
                ["until"] = ContextTools.Property("string", "checks_done (default), checks_pass, merged, closed or attention"),
                ["timeoutSeconds"] = ContextTools.Property("integer", "How long this call blocks, 1 to 600 (default 300)"),
                ["intervalSeconds"] = ContextTools.Property("integer", "Seconds between two reads of the forge, 5 to 120 (default 20)"),
            },
            required: ["pr"]),
        Annotations = new ToolAnnotations { ReadOnlyHint = true, OpenWorldHint = true },
    };

    /// <summary>Runs the tool.</summary>
    /// <param name="services">The request's services.</param>
    /// <param name="arguments">The call's arguments.</param>
    /// <param name="ct">Cancels the call.</param>
    /// <returns>The tool result.</returns>
    internal static async ValueTask<CallToolResult> Call(IServiceProvider services, IDictionary<string, JsonElement>? arguments, CancellationToken ct)
    {
        var refused = McpArguments.Only(Name, arguments, "pr", "until", "timeoutSeconds", "intervalSeconds");
        var pr = McpArguments.RequiredString(Name, arguments, "pr", "owner/name#42");
        var until = McpArguments.OptionalString(Name, arguments, "until");
        var timeout = McpArguments.OptionalLong(Name, arguments, "timeoutSeconds", 1, 600);
        var interval = McpArguments.OptionalLong(Name, arguments, "intervalSeconds", 5, 120);
        if (McpArguments.FirstError(refused, McpArguments.Failed(pr), McpArguments.Failed(until), McpArguments.Failed(timeout), McpArguments.Failed(interval)) is { } error)
        {
            return McpResults.Failure(services, error);
        }

        var answer = await services.GetRequiredService<IService<WaitForPullRequestRequest, WaitForPullRequestResponse>>()
            .Handle(new WaitForPullRequestRequest(pr.Value, until.Value, (int?)timeout.Value, (int?)interval.Value), ct).ConfigureAwait(false);
        return McpResults.From(services, answer, static a => a.TimedOut ? string.Create(CultureInfo.InvariantCulture, $"still waiting after {a.WaitedSeconds}s: {a.State}, checks {a.Checks}") : $"{a.Reason}: {a.State}, checks {a.Checks}", FencePlan.PrWait);
    }
}
