using System.Text.Json;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Skills;

namespace Aw.Sindri.Features.Boards;

/// <content>The run that succeeded without a pull request: a step reported done without code, so only the owner moves the card.</content>
internal sealed partial class BoardRunOutcomes
{
    private async ValueTask<Result<Outcome>> Decide(WorkflowRunId run, BoardRunTrigger started, CancellationToken cancellationToken)
    {
        var noCode = await EndedWithoutCode(run, new HashSet<string>(StringComparer.Ordinal), cancellationToken).ConfigureAwait(false);
        if (noCode.IsError)
        {
            return noCode.Error;
        }

        return noCode.Value
            ? new Outcome(BoardAutoMoveReasons.DoneWithoutCode)
            : await Move(run, started, cancellationToken).ConfigureAwait(false);
    }

    // why: a called workflow's 'done' published nothing either, so its caller's card must not move as if code shipped
    private async ValueTask<Result<bool>> EndedWithoutCode(WorkflowRunId run, HashSet<string> seen, CancellationToken cancellationToken)
    {
        if (!seen.Add(run.Value))
        {
            return false;
        }

        var nodes = await runs.NodeRuns(run, cancellationToken).ConfigureAwait(false);
        if (nodes.IsError)
        {
            return nodes.Error;
        }

        foreach (var node in nodes.Value.Where(static n => n.Status == NodeRunStatus.Succeeded))
        {
            if (ReportsDone(node.Output))
            {
                return true;
            }

            var called = await CalledRun(run, node.Output, cancellationToken).ConfigureAwait(false);
            if (called.IsError)
            {
                return called.Error;
            }

            if (called.Value is not { } child)
            {
                continue;
            }

            var inner = await EndedWithoutCode(child, seen, cancellationToken).ConfigureAwait(false);
            if (inner.IsError || inner.Value)
            {
                return inner;
            }
        }

        return false;
    }

    // the workflow run this node of 'run' called, or null when its output names none
    private async ValueTask<Result<WorkflowRunId?>> CalledRun(WorkflowRunId run, string? output, CancellationToken cancellationToken)
    {
        // why: any block may output a 'runId'; one that names no run of ours is not a called workflow
        if (Text(output, "runId") is not { } id || !WorkflowRunId.TryFrom(id, out var called))
        {
            return Results.Success<WorkflowRunId?>(value: null);
        }

        var child = await runs.Get(called, cancellationToken).ConfigureAwait(false);
        if (child.IsError)
        {
            return string.Equals(child.Error.Code, SindriErrors.GraphRunNotFound.Code, StringComparison.Ordinal)
                ? Results.Success<WorkflowRunId?>(value: null)
                : child.Error;
        }

        // why: 'workflow_result' names a run it only read; a called run names this one as its parent
        return string.Equals(Text(child.Value.Trigger, "parentRun"), run.Value, StringComparison.Ordinal)
            ? Results.Success<WorkflowRunId?>(child.Value.Id)
            : Results.Success<WorkflowRunId?>(value: null);
    }

    private static string? Text(string? json, string key)
    {
        if (json is null)
        {
            return null;
        }

        try
        {
            using var document = JsonDocument.Parse(json);
            return document.RootElement.ValueKind == JsonValueKind.Object
                && document.RootElement.TryGetProperty(key, out var value)
                && value.ValueKind == JsonValueKind.String
                    ? value.GetString()
                    : null;
        }
        catch (JsonException)   // boundary: a stored text that is not JSON names nothing
        {
            return null;
        }
    }

    private static bool ReportsDone(string? output)
    {
        if (output is null || !output.Contains(SkillReport.NoCodeOutcome, StringComparison.Ordinal))
        {
            return false;
        }

        try
        {
            using var document = JsonDocument.Parse(output);
            return document.RootElement.ValueKind == JsonValueKind.Object
                && document.RootElement.TryGetProperty("outcome", out var outcome)
                && outcome.ValueKind == JsonValueKind.String
                && outcome.ValueEquals(SkillReport.NoCodeOutcome);
        }
        catch (JsonException)
        {
            return true;   // why: a cut output that names the outcome holds the card; a wrong hold costs a manual move, a wrong move claims work shipped
        }
    }
}
