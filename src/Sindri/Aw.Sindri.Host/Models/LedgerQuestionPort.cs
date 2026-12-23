using System.Globalization;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Answers;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Lease;
using Aw.Sindri.Core.Ledger;
using Aw.Sindri.Core.Text;
using Aw.Sindri.Core.Triage;

namespace Aw.Sindri.Host.Models;

/// <summary>Posts an 'ask_owner' node's question as a 'workflow.question' event, which the needs-you view shows until it is answered or its run ends. The key is the run and node, so asking again adds nothing.</summary>
/// <param name="ledger">Appends the event.</param>
/// <param name="held">The lease this process holds.</param>
/// <param name="events">Builds the entry.</param>
/// <param name="callers">The caller, when there is one.</param>
/// <param name="scrubber">Scrubs every text of the question before the ledger stores them.</param>
/// <param name="triage">Queues a posted question for the owner-activated 'inbox-triage' workflow (Boards PR 7); the tries and waits run on the host's loop, not on this request.</param>
/// <param name="reader">Finds an agent session's last question.</param>
internal sealed class LedgerQuestionPort(ILedgerStore ledger, HeldLease held, EventFactory events, ICallerContextAccessor callers, ITextScrubber scrubber, IInboxTriageScheduler triage, ILedgerReader reader) : IQuestionPort
{
    public async ValueTask<Result<Unit>> Post(QuestionAsk ask, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(ask);
        if (held.Current is not { } grant)
        {
            return SindriErrors.NotRunning.With("the control plane doesn't hold the lease (fix: sindri)");
        }

        var key = await KeyOf(ask, cancellationToken).ConfigureAwait(false);
        if (key.IsError || key.Value is null)
        {
            return key.IsError ? key.Error : Unit.Value;
        }

        var payload = PayloadOf(ask);
        var entry = events.Entry(EventTypes.WorkflowQuestion, payload, key.Value);
        var appended = await ledger.Append(entry, grant, cancellationToken).ConfigureAwait(false);
        if (appended.IsError)
        {
            return appended.Error;
        }

        // why: the question is in the ledger and shows to the owner whatever the triage does, so a start that fails after its tries costs the owner nothing but the help
        if (ask.Launch is null)   // why: an agent's question goes to a live session, so no triage model answers it for the owner
        {
            triage.Schedule(payload, attempt: 1);
        }

        return Unit.Value;
    }

    private WorkflowQuestionPayload PayloadOf(QuestionAsk ask) =>
        new(ask.Run, ask.Node, scrubber.Scrub(ask.Question), [.. ask.Choices.Select(scrubber.Scrub)], Scrubbed(ask.Default), ask.TimeoutAt, callers.Current?.Actor ?? "service:workflow")
        {
            Launch = ask.Launch,
            ResultWritten = ask.ResultWritten,
            FreeText = ask.FreeText,
            Item = ask.Item,
            BatchWorkflow = ask.BatchWorkflow,
            Observed = Scrubbed(ask.Observed),
            Recommended = Scrubbed(ask.Recommended),
            Tradeoff = Scrubbed(ask.Tradeoff),
            Action = Scrubbed(ask.Action),
            Proof = ask.Proof?.Select(scrubber.Scrub).ToList(),
        };

    // The key the question is written under; null when this result file already asked it.
    private async ValueTask<Result<string?>> KeyOf(QuestionAsk ask, CancellationToken cancellationToken)
    {
        var first = QuestionAsks.Key(EventTypes.WorkflowQuestion, ask.Run, ask.Node, ask.Item);
        if (ask.Launch is null)
        {
            return first;
        }

        var latest = await QuestionAsks.Latest(reader, ask.Run, ask.Node, ask.Item, cancellationToken).ConfigureAwait(false);
        if (latest.IsError || latest.Value.Asked is not { } asked)
        {
            return latest.IsError ? latest.Error : first;
        }

        var seen = events.Payload<WorkflowQuestionPayload>(asked);
        if (seen.IsError)
        {
            return seen.Error;
        }

        return seen.Value.Launch == ask.Launch && seen.Value.ResultWritten == ask.ResultWritten
            ? null
            : string.Create(CultureInfo.InvariantCulture, $"{first}:q{latest.Value.Round + 1}");
    }

    public async ValueTask<Result<Unit>> Close(WorkflowRunId run, NodeId node, int? item, LaunchId launch, CancellationToken cancellationToken)
    {
        if (held.Current is not { } grant)
        {
            return SindriErrors.NotRunning.With("the control plane doesn't hold the lease (fix: sindri)");
        }

        var latest = await QuestionAsks.Latest(reader, run, node, item, cancellationToken).ConfigureAwait(false);
        if (latest.IsError || latest.Value.Asked is null)
        {
            return latest.IsError ? latest.Error : Unit.Value;
        }

        var asked = events.Payload<WorkflowQuestionPayload>(latest.Value.Asked);
        if (asked.IsError || asked.Value.Launch != launch)
        {
            return asked.IsError ? asked.Error : Unit.Value;
        }

        // why: one answer per round (the key), so a question already answered from the app stays as it was answered
        var answer = new GraphAnswer(run, node, Text: null, Choice: null, By: "service:workflow") { Item = item };
        var closed = new WorkflowAnsweredPayload(run, node, "answered in the terminal", answer.By) { Item = item };
        var appended = await ledger.Append(events.Entry(EventTypes.WorkflowAnswered, closed, QuestionAsks.RoundKey(EventTypes.WorkflowAnswered, answer, latest.Value.Round)), grant, cancellationToken).ConfigureAwait(false);
        return appended.IsError ? appended.Error : Unit.Value;
    }

    private string? Scrubbed(string? text) => text is null ? null : scrubber.Scrub(text);
}
