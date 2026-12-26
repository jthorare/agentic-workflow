using System.Text.Json;
using System.Text.Json.Nodes;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Answers;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Ledger;

namespace Aw.Sindri.Features.RerunWorkflowRun;

/// <summary>
/// Which re-runs the answers of one ended run ask for: a live run that succeeded, and each 'ask_owner' node of its revision with 'rerunOn' and 'rerunFrom' that a caller
/// (never the timeout) answered with that choice. A row a re-run copied from its source was not asked by this run, so it asks for nothing.
/// </summary>
/// <param name="workflows">The revisions.</param>
/// <param name="runs">The run and its node runs.</param>
/// <param name="ledger">Holds the question as it was shown.</param>
/// <param name="events">Reads the question's payload.</param>
internal sealed class AnswerRerunQuestions(IWorkflowStore workflows, IWorkflowRunStore runs, ILedgerStore ledger, EventFactory events)
{
    private const string Timeout = "timeout";

    internal async ValueTask<Result<IReadOnlyList<DueRerun>>> Due(WorkflowRunId id, CancellationToken cancellationToken)
    {
        var found = await runs.Get(id, cancellationToken).ConfigureAwait(false);
        if (found.IsError)
        {
            return string.Equals(found.Error.Code, SindriErrors.GraphRunNotFound.Code, StringComparison.Ordinal) ? Results.Success<IReadOnlyList<DueRerun>>([]) : found.Error;
        }

        var run = found.Value;
        if (run.Status != WorkflowRunStatus.Succeeded || !string.Equals(run.Mode, WorkflowRunMode.Live, StringComparison.Ordinal))
        {
            return Results.Success<IReadOnlyList<DueRerun>>([]);
        }

        var revision = await workflows.GetRevision(run.WorkflowId, run.Revision, cancellationToken).ConfigureAwait(false);
        if (revision.IsError)
        {
            return revision.Error;
        }

        var asking = revision.Value.Spec.Nodes.Where(Asks).ToList();
        return asking.Count == 0 ? Results.Success<IReadOnlyList<DueRerun>>([]) : await Answered(run, asking, cancellationToken).ConfigureAwait(false);
    }

    private async ValueTask<Result<IReadOnlyList<DueRerun>>> Answered(WorkflowRun run, List<GraphNode> asking, CancellationToken cancellationToken)
    {
        var rows = await runs.NodeRuns(run.Id, cancellationToken).ConfigureAwait(false);
        if (rows.IsError)
        {
            return rows.Error;
        }

        var due = new List<DueRerun>();
        foreach (var node in asking)
        {
            if (AskedFor(node, rows.Value) is not { } asked)
            {
                continue;
            }

            var shown = await Shown(run.Id, node.Id, cancellationToken).ConfigureAwait(false);
            if (shown.IsError)
            {
                return shown.Error;
            }

            if (shown.Value is { } question)
            {
                var input = AnswerRerunInput.Build(question, Text(asked.Output["note"]) ?? string.Empty);
                due.Add(new DueRerun(run, node.Id, asked.From, AskOwnerBlock.RerunOn(node.Config) ?? string.Empty, input, Text(asked.Output["answeredBy"]) ?? string.Empty));
            }
        }

        return Results.Success<IReadOnlyList<DueRerun>>(due);
    }

    private static bool Asks(GraphNode node) =>
        string.Equals(node.Type, "ask_owner", StringComparison.Ordinal) && AskOwnerBlock.RerunOn(node.Config) is not null && AskOwnerBlock.RerunFrom(node.Config) is not null;

    // the step to re-run from and the node's output, when a caller answered the node with its 'rerunOn'
    private static (string From, JsonObject Output)? AskedFor(GraphNode node, IReadOnlyList<NodeRun> rows)
    {
        var row = rows.FirstOrDefault(r => r.NodeId == node.Id && r.ItemIndex == 0 && r.Status == NodeRunStatus.Succeeded);
        if (Parse(row?.Output) is not { } output || AskOwnerBlock.RerunFrom(node.Config) is not { } from)
        {
            return null;
        }

        var chosen = string.Equals(Text(output["answer"]), AskOwnerBlock.RerunOn(node.Config), StringComparison.Ordinal);
        return chosen && Text(output["answeredBy"]) is { } by && !string.Equals(by, Timeout, StringComparison.Ordinal) ? (from, output) : null;
    }

    // why: only a run that asked has the question's event; a restored row of a re-run has none
    private async ValueTask<Result<string?>> Shown(WorkflowRunId run, NodeId node, CancellationToken cancellationToken)
    {
        var asked = await ledger.ByKey(QuestionAsks.Key(EventTypes.WorkflowQuestion, run, node), cancellationToken).ConfigureAwait(false);
        if (asked.IsError || asked.Value is null)
        {
            return asked.IsError ? asked.Error : Results.Success<string?>(value: null);
        }

        var payload = events.Payload<WorkflowQuestionPayload>(asked.Value);
        return payload.IsError ? payload.Error : Results.Success<string?>(payload.Value.Question);
    }

    private static JsonObject? Parse(string? text)
    {
        try
        {
            return text is null ? null : JsonNode.Parse(text) as JsonObject;
        }
        catch (JsonException)   // boundary: a stored output that is not JSON holds no answer
        {
            return null;
        }
    }

    private static string? Text(JsonNode? node) => node is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;
}
