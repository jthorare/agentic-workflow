using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Answers;
using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Graph.Schedule;

namespace Aw.Sindri.Features.ListWorkflows;

/// <summary>The workflows that are not archived (or, asked, all of them with the archived ones marked), by slug, each with who saved its newest revision.</summary>
/// <param name="workflows">The workflows and their revisions.</param>
/// <param name="runs">The runs behind the last-run chip and the strip (issue 3683).</param>
/// <param name="clock">The time the next run is measured from (issue 3683).</param>
/// <param name="asks">Which running runs wait on an answer; null reads none as waiting.</param>
internal sealed class ListWorkflowsService(IWorkflowStore workflows, IWorkflowRunStore runs, TimeProvider clock, QuestionAsks? asks = null) : IService<ListWorkflowsRequest, ListWorkflowsResponse>
{
    /// <summary>How many of a workflow's newest runs the row's strip holds.</summary>
    internal const int StripLength = 10;

    public async ValueTask<Result<ListWorkflowsResponse>> Handle(ListWorkflowsRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var listed = await workflows.List(request.IncludeArchived, cancellationToken).ConfigureAwait(false);
        if (listed.IsError)
        {
            return listed.Error;
        }

        var rows = new List<WorkflowSummary>(listed.Value.Count);
        foreach (var record in listed.Value)
        {
            var newest = await workflows.GetRevision(record.Id, record.LatestRevision, cancellationToken).ConfigureAwait(false);
            if (newest.IsError)
            {
                return newest.Error;
            }

            var row = await Row(record, newest.Value, cancellationToken).ConfigureAwait(false);
            if (row.IsError)
            {
                return row.Error;
            }

            rows.Add(row.Value);
        }

        return new ListWorkflowsResponse(rows);
    }

    // why: the trigger shown is the active revision's (what runs), else the newest; the strip is the newest runs of any status
    private async ValueTask<Result<WorkflowSummary>> Row(WorkflowRecord record, WorkflowRevision newest, CancellationToken cancellationToken)
    {
        var shown = record.ActiveRevision is { } active && active != record.LatestRevision ? await workflows.GetRevision(record.Id, active, cancellationToken).ConfigureAwait(false) : newest;
        if (shown.IsError)
        {
            return shown.Error;
        }

        var recent = await runs.Recent(record.Id, 0, StripLength, cancellationToken).ConfigureAwait(false);
        if (recent.IsError)
        {
            return recent.Error;
        }

        var strip = await Strip(recent.Value, cancellationToken).ConfigureAwait(false);
        if (strip.IsError)
        {
            return strip.Error;
        }

        var last = await Last(recent.Value, [newest, shown.Value], cancellationToken).ConfigureAwait(false);
        if (last.IsError)
        {
            return last.Error;
        }

        var trigger = WorkflowNextRun.Trigger(shown.Value.Spec);
        return new WorkflowSummary(record.Slug, record.Name, record.ActiveRevision, record.LatestRevision, newest.CreatedBy, newest.CreatedAt)
        {
            Archived = record.ArchivedAt is null ? null : true,
            Trigger = TriggerWords.Of(trigger, clock.LocalTimeZone, clock.GetUtcNow()),
            Paused = record.WasActivated && record.ActiveRevision is null,
            NextRunAt = WorkflowNextRun.Of(record, shown.Value.Spec, clock.GetUtcNow()),
            LastRun = last.Value is { } latest ? latest with { Status = strip.Value[0].Status } : null,
            Recent = strip.Value,
        };
    }

    // a running run that waits on an answer reads as waiting
    private async ValueTask<Result<List<WorkflowRecentRun>>> Strip(IReadOnlyList<WorkflowRun> recent, CancellationToken cancellationToken)
    {
        var waiting = await QuestionAsks.Waiting(asks, runs, recent, cancellationToken).ConfigureAwait(false);
        if (waiting.IsError)
        {
            return waiting.Error;
        }

        return recent.Select(r => new WorkflowRecentRun(r.Id, RunWords.Of(waiting.Value.Contains(r.Id) ? WorkflowRunStatus.Waiting : r.Status), r.StartedAt, RunWords.Seconds(r.StartedAt, r.EndedAt))).ToList();
    }

    // the newest run of the strip, with whether it did the work
    private async ValueTask<Result<WorkflowLastRun?>> Last(IReadOnlyList<WorkflowRun> recent, WorkflowRevision[] read, CancellationToken cancellationToken)
    {
        if (recent.Count == 0)
        {
            return Results.Success<WorkflowLastRun?>(value: null);
        }

        var newest = recent[0];
        var ended = await Undone(newest, read, cancellationToken).ConfigureAwait(false);
        return ended.IsError ? ended.Error : Results.Success<WorkflowLastRun?>(new WorkflowLastRun(newest.Id, RunWords.Of(newest.Status), newest.StartedAt) { Outcome = ended.Value });
    }

    // why: a run that succeeded may still say the work was not done; only that word is served, never the run's sentence, so the list holds no text from outside
    private async ValueTask<Result<string?>> Undone(WorkflowRun run, WorkflowRevision[] read, CancellationToken cancellationToken)
    {
        if (run.Status != WorkflowRunStatus.Succeeded)
        {
            return Results.Success<string?>(value: null);
        }

        var walked = await Walked(run, read, cancellationToken).ConfigureAwait(false);
        if (walked.IsError)
        {
            return string.Equals(walked.Error.Code, SindriErrors.GraphNotFound.Code, StringComparison.Ordinal) ? Results.Success<string?>(value: null) : walked.Error;
        }

        if (!walked.Value.Spec.Nodes.Any(static n => string.Equals(n.Type, "run_outcome", StringComparison.Ordinal)))
        {
            return Results.Success<string?>(value: null);
        }

        var rows = await runs.NodeRuns(run.Id, cancellationToken).ConfigureAwait(false);
        if (rows.IsError)
        {
            return rows.Error;
        }

        return Results.Success<string?>(RunOutcomes.Of(walked.Value.Spec, rows.Value) is { } said && !said.SaysDone() ? Word(said.Kind) : null);
    }

    // the revision the run walked: one the row already read, else read now
    private async ValueTask<Result<WorkflowRevision>> Walked(WorkflowRun run, WorkflowRevision[] read, CancellationToken cancellationToken) =>
        Array.Find(read, r => r.Revision == run.Revision) is { } held
            ? Results.Success(held)
            : await workflows.GetRevision(run.WorkflowId, run.Revision, cancellationToken).ConfigureAwait(false);

    private static string Word(string kind) =>
        string.Equals(kind, "stopped", StringComparison.Ordinal) || string.Equals(kind, "nothing", StringComparison.Ordinal) ? kind : "other";
}
