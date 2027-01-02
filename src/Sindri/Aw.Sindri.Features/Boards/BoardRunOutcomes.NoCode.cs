using System.Text.Json;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Skills;

namespace Aw.Sindri.Features.Boards;

/// <content>The run that succeeded without a pull request: a step reported done without code, so the automation doesn't move the card.</content>
internal sealed partial class BoardRunOutcomes
{
    private async ValueTask<Result<Outcome>> Decide(WorkflowRunId run, BoardRunTrigger started, CancellationToken cancellationToken)
    {
        var said = await Said(run, cancellationToken).ConfigureAwait(false);
        if (said.IsError)
        {
            return said.Error;
        }

        // why: the run hands the card to an agent, so it does not matter that its own steps made no code
        if (said.Value?.SaysNeedsSkill() == true)
        {
            return await Move(run, started, Ending.NeedsSkill, cancellationToken).ConfigureAwait(false);
        }

        var noCode = await EndedWithoutCode(run, new HashSet<string>(StringComparer.Ordinal), cancellationToken).ConfigureAwait(false);
        if (noCode.IsError)
        {
            return noCode.Error;
        }

        if (noCode.Value)
        {
            return new Outcome(BoardAutoMoveReasons.DoneWithoutCode);
        }

        var undone = await Undone(run, said.Value, cancellationToken).ConfigureAwait(false);
        return undone.IsError ? undone.Error : await Move(run, started, undone.Value ? Ending.Undone : Ending.Done, cancellationToken).ConfigureAwait(false);
    }

    // why: the run's own word wins; a run that says nothing is held by a called run that stopped ('nothing' there may be one empty step of a run that did work)
    private async ValueTask<Result<bool>> Undone(WorkflowRunId run, RunOutcome? said, CancellationToken cancellationToken) =>
        said is not null
            ? !said.SaysDone()
            : await CalledStopped(run, new HashSet<string>(StringComparer.Ordinal), cancellationToken).ConfigureAwait(false);

    private async ValueTask<Result<bool>> CalledStopped(WorkflowRunId run, HashSet<string> seen, CancellationToken cancellationToken)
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
            var called = await CalledRun(node, run, cancellationToken).ConfigureAwait(false);
            if (called.IsError)
            {
                return called.Error;
            }

            if (called.Value is not { } child)
            {
                continue;
            }

            var stopped = await Stopped(child.Id, seen, cancellationToken).ConfigureAwait(false);
            if (stopped.IsError || stopped.Value)
            {
                return stopped;
            }
        }

        return false;
    }

    // a called run that says how it ended is not looked into further
    private async ValueTask<Result<bool>> Stopped(WorkflowRunId run, HashSet<string> seen, CancellationToken cancellationToken)
    {
        var said = await Said(run, cancellationToken).ConfigureAwait(false);
        if (said.IsError)
        {
            return said.Error;
        }

        return said.Value is { } own
            ? string.Equals(own.Kind, "stopped", StringComparison.Ordinal)
            : await CalledStopped(run, seen, cancellationToken).ConfigureAwait(false);
    }

    // how the run says it ended, read as the run page reads it; null for a run that doesn't say
    private async ValueTask<Result<RunOutcome?>> Said(WorkflowRunId run, CancellationToken cancellationToken)
    {
        var found = await runs.Get(run, cancellationToken).ConfigureAwait(false);
        if (found.IsError)
        {
            return found.Error;
        }

        var revision = await workflows.GetRevision(found.Value.WorkflowId, found.Value.Revision, cancellationToken).ConfigureAwait(false);
        if (revision.IsError && !string.Equals(revision.Error.Code, SindriErrors.GraphNotFound.Code, StringComparison.Ordinal))
        {
            return revision.Error;   // why: read as "says nothing", a stopped run would move its card for good; a revision that no longer exists does say nothing
        }

        var nodes = await runs.NodeRuns(run, cancellationToken).ConfigureAwait(false);
        return nodes.IsError ? nodes.Error : Results.Success(RunOutcomes.Of(revision.IsError ? null : revision.Value.Spec, nodes.Value));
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

            var called = await CalledRun(node, run, cancellationToken).ConfigureAwait(false);
            if (called.IsError)
            {
                return called.Error;
            }

            if (called.Value is not { } child)
            {
                continue;
            }

            var inner = await EndedWithoutCode(child.Id, seen, cancellationToken).ConfigureAwait(false);
            if (inner.IsError || inner.Value)
            {
                return inner;
            }
        }

        return false;
    }

    // the run this step called, or null
    private async ValueTask<Result<WorkflowRun?>> CalledRun(NodeRun node, WorkflowRunId run, CancellationToken cancellationToken)
    {
        // why: any block may output a 'runId'; one that names no run of ours is not a called workflow
        if (Text(node.Output, "runId") is not { } id || !WorkflowRunId.TryFrom(id, out var called))
        {
            return Results.Success<WorkflowRun?>(value: null);
        }

        var child = await runs.Get(called, cancellationToken).ConfigureAwait(false);
        if (child.IsError)
        {
            return string.Equals(child.Error.Code, SindriErrors.GraphRunNotFound.Code, StringComparison.Ordinal)
                ? Results.Success<WorkflowRun?>(value: null)
                : child.Error;
        }

        // why: 'workflow_result' names a run it only read; a called run names this one as its parent
        return Results.Success(string.Equals(Text(child.Value.Trigger, "parentRun"), run.Value, StringComparison.Ordinal) ? child.Value : null);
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
