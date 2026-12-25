using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;

namespace Aw.Sindri.Features;

/// <summary>Which of a workflow's runs succeeded and say the work was not done: the word of the runs list and the Workflows list.</summary>
internal static class UndoneRuns
{
    /// <summary>The word of each such run; a run that did the work, or says nothing, is left out. Only the word is told, never the run's sentence, so a list holds no text from outside.</summary>
    /// <param name="workflows">The workflows.</param>
    /// <param name="runs">The runs.</param>
    /// <param name="read">Revisions of the workflow the caller has read already; they are not read again.</param>
    /// <param name="listed">The listed runs, all of one workflow.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>'stopped', 'nothing' or 'other' by run, or the error of a revision or node run read.</returns>
    public static async ValueTask<Result<Dictionary<WorkflowRunId, string>>> Of(IWorkflowStore workflows, IWorkflowRunStore runs, IReadOnlyList<WorkflowRevision> read, IReadOnlyList<WorkflowRun> listed, CancellationToken cancellationToken)
    {
        var words = new Dictionary<WorkflowRunId, string>();
        var succeeded = listed.Where(static r => r.Status == WorkflowRunStatus.Succeeded).ToList();
        var walked = await Specs(workflows, read, succeeded, cancellationToken).ConfigureAwait(false);
        if (walked.IsError)
        {
            return walked.Error;
        }

        var specs = walked.Value;
        var asked = succeeded.Where(r => specs.ContainsKey(r.Revision)).ToList();
        if (asked.Count == 0)
        {
            return words;
        }

        var rows = await runs.NodeRunsOf([.. asked.Select(static r => r.Id)], cancellationToken).ConfigureAwait(false);
        if (rows.IsError)
        {
            return rows.Error;
        }

        var byRun = rows.Value.ToLookup(static r => r.RunId);
        foreach (var run in asked)
        {
            if (RunOutcomes.Of(specs[run.Revision], [.. byRun[run.Id]]) is { } said && !said.SaysDone())
            {
                words[run.Id] = Word(said.Kind);
            }
        }

        return words;
    }

    // why: an unread revision fails the list, or a stopped run would show as succeeded; one that no longer exists, or has no 'run_outcome' step, leaves its runs as they are
    private static async ValueTask<Result<Dictionary<int, GraphSpec>>> Specs(IWorkflowStore workflows, IReadOnlyList<WorkflowRevision> read, List<WorkflowRun> succeeded, CancellationToken cancellationToken)
    {
        var specs = new Dictionary<int, GraphSpec>();
        foreach (var run in succeeded.DistinctBy(static r => r.Revision))
        {
            var walked = read.FirstOrDefault(r => r.Revision == run.Revision) is { } held
                ? Results.Success(held)
                : await workflows.GetRevision(run.WorkflowId, run.Revision, cancellationToken).ConfigureAwait(false);
            if (walked.IsError && !string.Equals(walked.Error.Code, SindriErrors.GraphNotFound.Code, StringComparison.Ordinal))
            {
                return walked.Error;
            }

            if (walked.IsSuccess && walked.Value.Spec.Nodes.Any(static n => string.Equals(n.Type, "run_outcome", StringComparison.Ordinal)))
            {
                specs[run.Revision] = walked.Value.Spec;
            }
        }

        return specs;
    }

    private static string Word(string kind) =>
        string.Equals(kind, "stopped", StringComparison.Ordinal) || string.Equals(kind, "nothing", StringComparison.Ordinal) ? kind : "other";
}
