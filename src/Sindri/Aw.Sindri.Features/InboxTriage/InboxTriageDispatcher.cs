using System.Text.Json.Nodes;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Triage;

namespace Aw.Sindri.Features.InboxTriage;

/// <summary>
/// Starts the 'inbox-triage' run of a posted question (Boards PR 7). A high-risk question starts nothing. The run's number is <see cref="GraphOccurrence.Of"/> of the question's key, so a second dispatch
/// finds SND-GRAPH-100 and is a dedupe, not a second run. A failed start waits and tries again, 1 s then 4 s, three tries in all: a longer outage leaves the question with the owner, which is the safe side.
/// </summary>
/// <param name="workflows">Finds the workflow and its active revision.</param>
/// <param name="starter">Starts the run.</param>
/// <param name="time">The clock the waits use.</param>
internal sealed class InboxTriageDispatcher(IWorkflowStore workflows, IGraphRunStarter starter, TimeProvider time) : IInboxTriageDispatcher
{
    /// <summary>How many times a start is tried.</summary>
    internal const int Tries = 3;

    private static readonly TimeSpan[] _waits = [TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(4)];

    public async ValueTask<Result<TriageDispatch>> Dispatch(WorkflowQuestionPayload question, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(question);
        // why: a question the triage workflow itself asks is the owner's by definition; triaging it would ask the triage to answer its own question
        if (question.Run.Value.StartsWith(TriageAuthority.WorkflowSlug + "@", StringComparison.Ordinal) || TriageRules.RiskOf(question) == TriageRisk.High)
        {
            return TriageDispatch.Held;
        }

        var listed = await workflows.List(includeArchived: false, cancellationToken).ConfigureAwait(false);
        if (listed.IsError)
        {
            return listed.Error;
        }

        if (listed.Value.FirstOrDefault(static w => string.Equals(w.Slug.Value, TriageAuthority.WorkflowSlug, StringComparison.Ordinal)) is not { ActiveRevision: { } revision } workflow)
        {
            return TriageDispatch.NoWorkflow;
        }

        var spec = await workflows.GetRevision(workflow.Id, revision, cancellationToken).ConfigureAwait(false);
        if (spec.IsError)
        {
            return spec.Error;
        }

        var key = TriageRules.KeyOf(question.Run, question.Node, question.Item);
        var request = new GraphStartRequest(workflow.Id, workflow.Slug, revision, GraphOccurrence.Of("triage:" + key), Trigger(key, question), GraphConcurrencyParser.Parse(spec.Value.Spec.Concurrency));
        return await StartWithBackoff(request, cancellationToken).ConfigureAwait(false);
    }

    private async ValueTask<Result<TriageDispatch>> StartWithBackoff(GraphStartRequest request, CancellationToken cancellationToken)
    {
        for (var attempt = 1; ; attempt++)
        {
            var started = await starter.Start(request, cancellationToken).ConfigureAwait(false);
            if (!started.IsError)
            {
                return TriageDispatch.Started;
            }

            if (string.Equals(started.Error.Code, SindriErrors.GraphRunIdTaken.Code, StringComparison.Ordinal))
            {
                return TriageDispatch.Deduplicated;
            }

            if (attempt >= Tries)
            {
                return started.Error;
            }

            await Task.Delay(_waits[attempt - 1], time, cancellationToken).ConfigureAwait(false);
        }
    }

    // the trigger carries the key the 'triage_answer' node reads and the question the workflow's model decides on
    private static string Trigger(string key, WorkflowQuestionPayload question) =>
        new JsonObject
        {
            ["kind"] = "inbox_triage",
            ["payload"] = new JsonObject
            {
                ["key"] = key,
                ["question"] = question.Question,
                ["choices"] = new JsonArray([.. question.Choices.Select(static c => (JsonNode?)JsonValue.Create(c))]),
                ["run"] = question.Run.Value,
                ["node"] = question.Node.Value,
            },
        }.ToJsonString();
}
