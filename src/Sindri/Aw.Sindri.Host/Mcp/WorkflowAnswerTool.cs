using System.Text.Json;
using System.Text.Json.Nodes;
using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Features.AnswerQuestion;
using ModelContextProtocol.Protocol;

namespace Aw.Sindri.Host.Mcp;

/// <summary>
/// workflow_answer (agent-first PR 9): answers an 'ask_owner' node's question, one call to the AnswerQuestion service 'POST /sindri/workflow-runs/{run}/nodes/{node}/answer' calls.
/// Any caller may answer a low-risk question, and the answer is attributed to the caller, so a launched session that answers its own run's question shows as 'session:launch:&lt;launch id&gt;' on the timeline.
/// A high-risk question (a push, merge, deploy, delete or extra usage) is answered by a person or an agent session; a service gets SND-TRIAGE-001.
/// </summary>
internal static class WorkflowAnswerTool
{
    /// <summary>workflow_answer's name.</summary>
    internal const string Name = "workflow_answer";

    /// <summary>The tool's definition.</summary>
    internal static Tool Tool { get; } = new()
    {
        Name = Name,
        Description = "Answer the question a workflow's ask_owner node is waiting on. Give the run id (<slug>@<revision>:<occurrence>), the node id and exactly one of text or choice; a node inside a for_each loop also needs the item. An optional note (up to 16000 characters) is kept with the answer. "
            + "The answer is recorded under your session. A high-risk question (a push, merge, deploy, delete or extra usage) is answered by a person or an agent session; a service is refused with SND-TRIAGE-001. A workflow can add its own rule in a step after the question. The built-in Board pipeline does: there only a person may answer 'build' or 'revise' on the plan, and a session's such answer fails the run. A saved copy follows its own steps. A session may answer 'stop'. The workflow takes it only while that node waits, and a choice must be one the node offers.",
        InputSchema = ContextTools.Schema(new JsonObject
        {
            ["run"] = ContextTools.Property("string", "The run id, e.g. nightly@3:12"),
            ["node"] = ContextTools.Property("string", "The ask_owner node's id, e.g. ask"),
            ["text"] = ContextTools.Property("string", "A free-text answer (when the node offers no choices)"),
            ["choice"] = ContextTools.Property("string", "One of the node's choices"),
            ["item"] = ContextTools.Property("integer", "For an ask_owner node inside a for_each loop: the item's position in the loop, counted from 1", minimum: 1),
            ["note"] = ContextTools.Property("string", "Words to keep beside the text or choice; later steps read {{<node>.note}}. Not an answer by itself"),
        }, required: ["run", "node"]),
        Annotations = new ToolAnnotations { ReadOnlyHint = false, DestructiveHint = false, IdempotentHint = false, OpenWorldHint = false },
    };

    /// <summary>Runs workflow_answer.</summary>
    /// <param name="services">The request's services.</param>
    /// <param name="arguments">The call's arguments.</param>
    /// <param name="ct">Cancels the call.</param>
    /// <returns>The tool result.</returns>
    internal static async ValueTask<CallToolResult> Call(IServiceProvider services, IDictionary<string, JsonElement>? arguments, CancellationToken ct)
    {
        var refused = McpArguments.Only(Name, arguments, "run", "node", "text", "choice", "item", "note");
        var run = McpArguments.RequiredString(Name, arguments, "run", "nightly@3:12");
        var node = McpArguments.RequiredString(Name, arguments, "node", "ask");
        var text = McpArguments.OptionalString(Name, arguments, "text");
        var choice = McpArguments.OptionalString(Name, arguments, "choice");
        var note = McpArguments.OptionalString(Name, arguments, "note");
        var item = McpArguments.OptionalLong(Name, arguments, "item", min: 1, max: int.MaxValue);
        if (McpArguments.FirstError(refused, McpArguments.Failed(run), McpArguments.Failed(node), McpArguments.Failed(text), McpArguments.Failed(choice), McpArguments.Failed(item), McpArguments.Failed(note)) is { } error)
        {
            return McpResults.Failure(services, error);
        }

        var ids = Ids(run.Value, node.Value);
        if (ids.IsError)
        {
            return McpResults.Failure(services, ids.Error);
        }

        var by = services.GetRequiredService<ICallerContextAccessor>().Current?.Actor ?? "service:host";
        var answer = await services.GetRequiredService<IService<AnswerQuestionRequest, AnswerQuestionResponse>>()
            .Handle(new AnswerQuestionRequest(ids.Value.Run, ids.Value.Node, text.Value, choice.Value, by, item.Value is { } at ? (int)at : null) { Note = note.Value }, ct).ConfigureAwait(false);
        return McpResults.From(services, answer, static a => $"answered {a.Run.Value}/{a.Node.Value} as {a.AnsweredBy}");
    }

    private static Result<(WorkflowRunId Run, NodeId Node)> Ids(string run, string node)
    {
        if (!WorkflowRunId.TryFrom(run, out var parsedRun))
        {
            return SindriErrors.InvalidInput.With($"'{run}' is not a run id ('<slug>@<revision>:<occurrence>'; fix: use the run id workflow runs list gives)");
        }

        return NodeId.TryFrom(node, out var parsedNode)
            ? (parsedRun, parsedNode)
            : SindriErrors.InvalidInput.With($"'{node}' is not a node id (a lowercase letter, then lowercase letters, digits and '_')");
    }
}
