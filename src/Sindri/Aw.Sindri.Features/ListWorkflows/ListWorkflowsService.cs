using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core.Answers;
using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Graph.Schedule;
using Aw.Sindri.Core.RunReads;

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

        var undone = await UndoneRuns.Of(workflows, runs, [newest, shown.Value], recent.Value, cancellationToken).ConfigureAwait(false);
        if (undone.IsError)
        {
            return undone.Error;
        }

        var strip = await Strip(recent.Value, undone.Value, cancellationToken).ConfigureAwait(false);
        if (strip.IsError)
        {
            return strip.Error;
        }

        var trigger = WorkflowNextRun.Trigger(shown.Value.Spec);
        return new WorkflowSummary(record.Slug, record.Name, record.ActiveRevision, record.LatestRevision, newest.CreatedBy, newest.CreatedAt)
        {
            Archived = record.ArchivedAt is null ? null : true,
            Trigger = TriggerWords.Of(trigger, clock.LocalTimeZone, clock.GetUtcNow()),
            Paused = record.WasActivated && record.ActiveRevision is null,
            NextRunAt = WorkflowNextRun.Of(record, shown.Value.Spec, clock.GetUtcNow()),
            LastRun = strip.Value is [var last, ..] ? new WorkflowLastRun(last.Run, last.Status, last.StartedAt) { Outcome = last.Outcome } : null,
            Recent = strip.Value,
        };
    }

    // a running run that waits on an answer reads as waiting
    private async ValueTask<Result<List<WorkflowRecentRun>>> Strip(IReadOnlyList<WorkflowRun> recent, Dictionary<WorkflowRunId, string> undone, CancellationToken cancellationToken)
    {
        var waiting = await QuestionAsks.Waiting(asks, runs, recent, cancellationToken).ConfigureAwait(false);
        if (waiting.IsError)
        {
            return waiting.Error;
        }

        return recent.Select(r => new WorkflowRecentRun(r.Id, RunWords.Of(waiting.Value.Contains(r.Id) ? WorkflowRunStatus.Waiting : r.Status), r.StartedAt, RunWords.Seconds(r.StartedAt, r.EndedAt)) { Outcome = undone.GetValueOrDefault(r.Id) }).ToList();
    }
}
