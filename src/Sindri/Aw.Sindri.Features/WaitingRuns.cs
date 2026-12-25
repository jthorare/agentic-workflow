using Aw.Kernel;
using Aw.Sindri.Core.Answers;
using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Runs;

namespace Aw.Sindri.Features;

/// <summary>Which runs the list routes serve as waiting: the stored status stays 'running' while a step's question is open.</summary>
internal static class WaitingRuns
{
    // The runs with a step whose question is open: they read as waiting, not running (issue 5895).
    internal static async ValueTask<Result<HashSet<WorkflowRunId>>> Of(IWorkflowRunStore runs, QuestionAsks? asks, IEnumerable<WorkflowRun> page, CancellationToken cancellationToken)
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
}
