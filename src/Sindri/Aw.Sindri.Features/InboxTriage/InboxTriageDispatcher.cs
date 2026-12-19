using System.Globalization;
using System.Text.Json.Nodes;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Triage;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.InboxTriage;

/// <summary>
/// Starts the 'inbox-triage' run of a posted question (Boards PR 7). It reads the question's stored triage row first and waits for it (the projector may not have folded the question yet, SND-TRIAGE-004), then
/// holds a question the row doesn't let triage answer: a high-risk one the owner has not cleared, or one that is not open. The run's number is <see cref="GraphOccurrence.Of"/> of the question's key and the
/// attempt, so a second dispatch of the same attempt finds SND-GRAPH-100 and is a dedupe, while an owner reopen (the next attempt) starts a new run. A failed step waits and tries again, 1 s then 4 s, three tries
/// in all: a longer outage leaves the question with the owner, which is the safe side.
/// </summary>
/// <param name="workflows">Finds the workflow and its active revision.</param>
/// <param name="starter">Starts the run.</param>
/// <param name="views">Reads the question's triage row.</param>
/// <param name="time">The clock the waits use.</param>
internal sealed class InboxTriageDispatcher(IWorkflowStore workflows, IGraphRunStarter starter, IViewReader views, TimeProvider time) : IInboxTriageDispatcher
{
    /// <summary>How many times a dispatch is tried.</summary>
    internal const int Tries = 3;

    private static readonly TimeSpan[] _waits = [TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(4)];

    public async ValueTask<Result<TriageDispatch>> Dispatch(WorkflowQuestionPayload question, int attempt, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(question);
        // why: a question the triage workflow itself asks is the owner's by definition; triaging it would ask the triage to answer its own question
        if (TriageRules.IsTriageRun(question.Run))
        {
            return TriageDispatch.Held;
        }

        for (var tried = 1; ; tried++)
        {
            var done = await Once(question, attempt, cancellationToken).ConfigureAwait(false);
            if (!done.IsError || tried >= Tries)
            {
                return done;
            }

            await Task.Delay(_waits[tried - 1], time, cancellationToken).ConfigureAwait(false);
        }
    }

    private async ValueTask<Result<TriageDispatch>> Once(WorkflowQuestionPayload question, int attempt, CancellationToken cancellationToken)
    {
        var key = TriageRules.KeyOf(question.Run, question.Node, question.Item);
        var found = await views.Get<InboxTriageRow>(ViewNames.InboxTriage, key, cancellationToken).ConfigureAwait(false);
        if (found.IsError)
        {
            return found.Error;
        }

        // why: no row, or a row older than this attempt, means the projector has not folded the question or the reopen yet: wait, don't start a run that would read a stale row
        if (found.Value is not { } row || row.Attempt < attempt)
        {
            return SindriErrors.TriageNotFound.With($"the triage row of '{key}' is not in the views yet");
        }

        if (row.State != TriageState.Open || (row.Risk == TriageRisk.High && !row.OwnerCleared))
        {
            return TriageDispatch.Held;
        }

        return await Start(question, key, attempt, cancellationToken).ConfigureAwait(false);
    }

    private async ValueTask<Result<TriageDispatch>> Start(WorkflowQuestionPayload question, string key, int attempt, CancellationToken cancellationToken)
    {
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

        var request = new GraphStartRequest(workflow.Id, workflow.Slug, revision, GraphOccurrence.Of(string.Create(CultureInfo.InvariantCulture, $"triage:{key}:{attempt}")), Trigger(key, question), GraphConcurrencyParser.Parse(spec.Value.Spec.Concurrency));
        var started = await starter.Start(request, cancellationToken).ConfigureAwait(false);
        if (!started.IsError)
        {
            return TriageDispatch.Started;
        }

        return string.Equals(started.Error.Code, SindriErrors.GraphRunIdTaken.Code, StringComparison.Ordinal) ? TriageDispatch.Deduplicated : started.Error;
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
