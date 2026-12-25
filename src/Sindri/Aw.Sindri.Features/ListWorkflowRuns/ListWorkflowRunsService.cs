using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Answers;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Failures;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.ListWorkflowRuns;

/// <summary>
/// A page of a workflow's runs, newest first, kept by the request's filter (#4334) in the store's query; an unknown slug is SND-GRAPH-008 (an archived workflow keeps its runs readable),
/// an unknown 'before' run SND-GRAPH-101 and a 'before' run of another workflow SND-GRAPH-134.
/// </summary>
/// <param name="workflows">The workflows.</param>
/// <param name="runs">The runs.</param>
/// <param name="asks">Which running runs wait on an answer; null reads none as waiting.</param>
/// <param name="views">Names the card a run is about; null names it from the trigger alone.</param>
internal sealed class ListWorkflowRunsService(IWorkflowStore workflows, IWorkflowRunStore runs, QuestionAsks? asks = null, IViewReader? views = null) : IService<ListWorkflowRunsRequest, ListWorkflowRunsResponse>
{
    /// <summary>How many runs a page holds when the call names no limit, and the most it holds when the limit is larger.</summary>
    internal const int Newest = 50;

    public async ValueTask<Result<ListWorkflowRunsResponse>> Handle(ListWorkflowRunsRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var listed = await workflows.List(includeArchived: true, cancellationToken).ConfigureAwait(false);
        if (listed.IsError)
        {
            return listed.Error;
        }

        var record = listed.Value.FirstOrDefault(r => r.Slug == request.Slug);
        if (record is null)
        {
            return SindriErrors.GraphNotFound.With($"no workflow '{request.Slug.Value}'; list the workflows to see what exists");
        }

        var query = await Query(record, request.Filter, cancellationToken).ConfigureAwait(false);
        if (query.IsError)
        {
            return query.Error;
        }

        var limit = Math.Clamp(request.Limit, 1, Newest);
        var found = await runs.Find(record.Id, query.Value, Math.Max(request.Offset, 0), limit + 1, cancellationToken).ConfigureAwait(false);
        if (found.IsError)
        {
            return found.Error;
        }

        var rows = found.Value.Take(limit).ToList();
        var titles = await Titles(record.Id, rows, cancellationToken).ConfigureAwait(false);
        var waiting = await Waiting(rows, cancellationToken).ConfigureAwait(false);
        if (waiting.IsError)
        {
            return waiting.Error;
        }

        var subjects = await Subjects(rows, cancellationToken).ConfigureAwait(false);
        List<WorkflowRunSummary> page = [.. rows.Select(r => new WorkflowRunSummary(r.Id, r.Revision, RunWords.Of(waiting.Value.Contains(r.Id) ? WorkflowRunStatus.Waiting : r.Status), RunWords.TriggerWord(r.Trigger), r.StartedAt, r.EndedAt, r.Error, Sentence(r, titles)) { Seconds = RunWords.Seconds(r.StartedAt, r.EndedAt), Result = RunWords.Result(r), Subject = subjects[r.Id] })];
        var more = found.Value.Count > limit;
        return new ListWorkflowRunsResponse(record.Slug, page, more, Next: more ? page[^1].Id : null);
    }

    // The runs of the page with a step whose question is open: they read as waiting, not running (issue 5895).
    private async ValueTask<Result<HashSet<WorkflowRunId>>> Waiting(List<WorkflowRun> page, CancellationToken cancellationToken)
    {
        var waiting = new HashSet<WorkflowRunId>();
        if (asks is null)
        {
            return waiting;
        }

        foreach (var run in page.Where(static r => r.Status == WorkflowRunStatus.Running))
        {
            var rows = await runs.NodeRuns(run.Id, cancellationToken).ConfigureAwait(false);
            if (rows.IsError)
            {
                return rows.Error;
            }

            foreach (var row in rows.Value.Where(static r => r.Status == NodeRunStatus.Running))
            {
                var open = await asks.Open(new GraphAnswer(run.Id, row.NodeId, Text: null, Choice: null, By: string.Empty) { Item = row.ItemIndex > 0 ? row.ItemIndex : null }, cancellationToken).ConfigureAwait(false);
                if (open.IsError)
                {
                    return open.Error;
                }

                if (open.Value is not null)
                {
                    _ = waiting.Add(run.Id);
                    break;
                }
            }
        }

        return waiting;
    }

    // The card each run of the page is about (issue 6443).
    private async ValueTask<Dictionary<WorkflowRunId, string?>> Subjects(List<WorkflowRun> page, CancellationToken cancellationToken)
    {
        var subjects = new Dictionary<WorkflowRunId, string?>();
        foreach (var run in page)
        {
            subjects[run.Id] = await RunSubject.Read(views, run.Trigger, cancellationToken).ConfigureAwait(false);
        }

        return subjects;
    }

    // why: the row says why in the §6.1 words, naming the step by its title (#3304); one revision read per revision a failed run on this page walked, never one per run
    private static string? Sentence(WorkflowRun run, Dictionary<int, Dictionary<string, string>> titles) =>
        run.Status == WorkflowRunStatus.Failed && run.Error is { } error && titles.TryGetValue(run.Revision, out var named) ? StepFailures.ForRun(error, named)?.Sentence : null;

    // Each node's title (its own, else its block kind in words) per revision a failed run walked; a revision the store can't give leaves those rows with their error only.
    private async ValueTask<Dictionary<int, Dictionary<string, string>>> Titles(WorkflowId workflow, List<WorkflowRun> page, CancellationToken cancellationToken)
    {
        var titles = new Dictionary<int, Dictionary<string, string>>();
        foreach (var revision in page.Where(static r => r.Status == WorkflowRunStatus.Failed && r.Error is not null).Select(static r => r.Revision).Distinct())
        {
            var read = await workflows.GetRevision(workflow, revision, cancellationToken).ConfigureAwait(false);
            if (read.IsSuccess)
            {
                titles[revision] = read.Value.Spec.Nodes.ToDictionary(static n => n.Id.Value, static n => StepTitle.Of(n), StringComparer.Ordinal);
            }
        }

        return titles;
    }

    // why: the cursor is a run id; the store pages from that run's start time and occurrence, so the run is read once here, and one of another workflow is refused rather than paging from it
    private async ValueTask<Result<WorkflowRunQuery>> Query(WorkflowRecord record, RunsFilter filter, CancellationToken cancellationToken)
    {
        if (filter.Before is not { } cursor)
        {
            return new WorkflowRunQuery(filter.Statuses, filter.Since, filter.Until, Before: null);
        }

        var before = await runs.Get(cursor, cancellationToken).ConfigureAwait(false);
        if (before.IsError)
        {
            return before.Error;
        }

        return before.Value.WorkflowId == record.Id
            ? new WorkflowRunQuery(filter.Statuses, filter.Since, filter.Until, before.Value)
            : SindriErrors.GraphRunsFilterInvalid.With($"'before': '{cursor.Value}' is not a run of {record.Slug.Value}; send the 'next' of this workflow's page");
    }
}
