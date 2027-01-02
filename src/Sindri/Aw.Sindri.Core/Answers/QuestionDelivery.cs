using System.Globalization;
using System.Text;
using Aw.Kernel;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Lease;
using Aw.Sindri.Core.Ledger;
using Aw.Sindri.Core.TerminalDelivery;
using Aw.Sindri.Core.Text;

namespace Aw.Sindri.Core.Answers;

/// <summary>
/// Delivers an answer to the workflow that waits for it, for every way to answer ('sindri answer', the workflow_answer tool and a Home decision, issue 5251): an answer is a text or a choice (not both), the run must
/// still be going, and the workflow decides whether the node is waiting and takes it as one of its choices. Once the workflow took the answer, 'workflow.answered' records who gave it (the caller's actor:
/// 'human:&lt;client&gt;' for a person, 'session:launch:&lt;launch id&gt;' for a session Sindri launched, 'session:&lt;client&gt;' for any other session). A note beside the answer goes with it; a question an
/// agent asked takes none.
/// </summary>
/// <param name="runs">The runs.</param>
/// <param name="asks">Which workflow waits, and whether the question is still the one the caller saw.</param>
/// <param name="routes">Where the answer goes: the run's workflow, or the agent session that asked.</param>
/// <param name="ledger">Appends 'workflow.answered'.</param>
/// <param name="held">The lease this process holds.</param>
/// <param name="events">Builds the entry.</param>
/// <param name="scrubber">Scrubs the answer before the ledger stores it; the workflow gets the answer as given.</param>
public sealed class QuestionDelivery(IWorkflowRunStore runs, QuestionAsks asks, AnswerRoutes routes, ILedgerStore ledger, HeldLease held, EventFactory events, ITextScrubber scrubber)
{
    /// <summary>Maximum length in characters of a delivered answer text or choice.</summary>
    public const int AnswerMax = 4000;

    /// <summary>Maximum length in characters of the note beside an answer.</summary>
    public const int NoteMax = 16_000;

    /// <summary>How much of the answer a run already took is shown to someone who sent another one.</summary>
    private const int ShownAnswerMax = 120;

    /// <summary>Checks and delivers <paramref name="answer"/>, then records it.</summary>
    /// <param name="answer">The answer; its batch workflow is looked up here.</param>
    /// <param name="expected">The version of the question the caller saw (its ledger sequence), checked as the last thing before the delivery; null skips the check.</param>
    /// <param name="cancellationToken">Cancels the delivery.</param>
    /// <returns>The answer as the node hands it on, or the refusal.</returns>
    public async ValueTask<Result<string>> Deliver(GraphAnswer answer, long? expected, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(answer);
        var taken = Checked(answer);
        if (taken.IsError)
        {
            return taken.Error;
        }

        (answer, var given) = taken.Value;
        if (await RunRefusal(answer, cancellationToken).ConfigureAwait(false) is { } refused)
        {
            return refused.Code == SindriErrors.GraphRunEnded.Code
                ? await AfterEnd(answer, given, refused, cancellationToken).ConfigureAwait(false)
                : refused;
        }

        // why: the lease is checked before the answer is delivered, so a refusal leaves the question open and a retry works
        if (held.Current is not { } grant)
        {
            return SindriErrors.NotRunning.With("the control plane doesn't hold the lease (fix: sindri)");
        }

        var open = await asks.Open(answer, cancellationToken).ConfigureAwait(false);
        if (open.IsError)
        {
            return open.Error;
        }

        if (open.Value is { Payload.HumanOnly: true } && HumanOnlyRefusal(answer) is { } notOwner)
        {
            return notOwner;
        }

        var send = new Send(answer, given, expected, grant);
        return open.Value is { Payload.Launch: { } launch } agents
            ? await Say(send, agents.Round, launch, cancellationToken).ConfigureAwait(false)
            : await ToWorkflow(send, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Why this caller may not answer a question that is only for the owner, or null when it may.</summary>
    /// <param name="answer">The answer, with who gives it.</param>
    /// <returns>The refusal, or null.</returns>
    public static Error? HumanOnlyRefusal(GraphAnswer answer)
    {
        ArgumentNullException.ThrowIfNull(answer);
        return Commands.OwnerApproval.IsOwner(answer.By)
            ? null
            : SindriErrors.AuthRefused.With(
                $"'{answer.Node.Value}' asks the owner only; nothing was answered (fix: answer it yourself in the app or with 'sindri answer')");
    }

    private async ValueTask<Result<string>> ToWorkflow(Send send, CancellationToken cancellationToken)
    {
        var batch = await ResolveBatch(send.Answer, send.Expected, cancellationToken).ConfigureAwait(false);
        if (batch.IsError)
        {
            return batch.Error;
        }

        // why: nothing is read between this check and the delivery; after it only the workflow itself can tell that the node stopped waiting, and it refuses then
        if (send.Expected is { } version && await asks.Moved(send.Answer, version, cancellationToken).ConfigureAwait(false) is { } moved)
        {
            return moved;
        }

        var target = send.Answer with { BatchWorkflow = batch.Value };
        var delivered = await routes.Workflow.Answer(target, cancellationToken).ConfigureAwait(false);
        return delivered.IsError
            ? await Settle(target, send.Given, delivered.Error, send.Grant).ConfigureAwait(false)
            : await Record(send.Answer, send.Given, send.Grant, round: 1).ConfigureAwait(false);
    }

    // why: a question an agent asked is answered in its terminal; the workflow only watches that session, so it is told nothing (issue 5895)
    private async ValueTask<Result<string>> Say(Send send, int round, LaunchId launch, CancellationToken cancellationToken)
    {
        if (await Unsayable(send, cancellationToken).ConfigureAwait(false) is { } unsayable)
        {
            return unsayable;
        }

        var node = send.Answer.Node.Value;
        var typed = await routes.Session.Send(launch, send.Given, CancellationToken.None).ConfigureAwait(false);
        if (CardReplyRefusals.Reason(typed) is { } why)
        {
            return SindriErrors.InvalidInput.With(why);
        }

        if (typed == CardReplySend.Refused)
        {
            return SindriErrors.GraphNotWaiting.With($"the session of '{node}' took no input (it may have ended)");
        }

        // why: as a card reply, a send Sindri can't confirm is kept as sent, so a second click never types the answer twice
        var recorded = await Record(send.Answer, send.Given, send.Grant, round).ConfigureAwait(false);
        return recorded.IsError || typed is CardReplySend.Sent or CardReplySend.Unchecked
            ? recorded
            : SindriErrors.ServiceFailed.With($"Sindri doesn't know whether the session of '{node}' got your answer and will not send it again; look at its terminal");
    }

    /// <summary>Why the answer can't be typed to the agent: its question moved on, or it carries a note. Null when it can.</summary>
    private async ValueTask<Error?> Unsayable(Send send, CancellationToken cancellationToken)
    {
        if (send.Expected is { } version && await asks.Moved(send.Answer, version, cancellationToken).ConfigureAwait(false) is { } moved)
        {
            return moved;
        }

        // why: the answer is typed into the agent's one-line input box, which cannot take a long note; refusing keeps the question open
        return send.Answer.Note is null
            ? null
            : SindriErrors.InvalidInput.With($"the question of '{send.Answer.Node.Value}' came from an agent and takes no note; nothing was sent (fix: put the words in the text of your answer)");
    }

    // why: a run that ended may have ended on this very answer, sent before with its reply lost (issue 5659)
    private async ValueTask<Result<string>> AfterEnd(GraphAnswer answer, string given, Error failed, CancellationToken cancellationToken)
    {
        if (held.Current is not { } grant)
        {
            return failed;
        }

        var batch = await asks.Batch(answer, cancellationToken).ConfigureAwait(false);
        return batch.IsError ? failed : await Settle(answer with { BatchWorkflow = batch.Value }, given, failed, grant).ConfigureAwait(false);
    }

    /// <summary>Asks the workflow which answer it took before the caller hears of a failure: the same answer by the same one is done, another one is named, and none is the failure itself (issue 5659).</summary>
    private async ValueTask<Result<string>> Settle(GraphAnswer answer, string given, Error failed, LeaseGrant grant)
    {
        var lost = failed.Code == SindriErrors.EngineUnavailable.Code;
        if (!lost && failed.Code != SindriErrors.GraphNotWaiting.Code && failed.Code != SindriErrors.GraphRunEnded.Code)
        {
            return failed;
        }

        // why: a caller who went away is one way to lose the reply, so its token must not stop the question; the port limits it
        var asked = await routes.Workflow.Taken(answer, CancellationToken.None).ConfigureAwait(false);
        if (asked.IsError)
        {
            return lost ? SindriErrors.EngineUnavailable.With($"Sindri doesn't know whether your answer arrived, so send the same answer again (the run never takes it twice): {failed.Message}") : failed;
        }

        if (asked.Value is { } taken)
        {
            return Refusal(taken, answer, given) is { } other ? other : await Record(answer, given, grant, round: 1).ConfigureAwait(false);
        }

        return lost ? SindriErrors.EngineUnavailable.With($"the workflow does not have your answer, so send it again (the run never takes it twice): {failed.Message}") : failed;
    }

    /// <summary>Null when the workflow took this very answer from this very caller, else the refusal that names the one it took.</summary>
    private Error? Refusal(GraphAnswer taken, GraphAnswer sent, string given)
    {
        var words = string.IsNullOrWhiteSpace(taken.Text) ? taken.Choice ?? string.Empty : taken.Text;
        var sameNote = string.Equals(taken.Note, sent.Note, StringComparison.Ordinal);
        return sameNote && string.Equals(words, given, StringComparison.Ordinal) && string.Equals(taken.By, sent.By, StringComparison.Ordinal)
            ? null
            : SindriErrors.GraphNotWaiting.With($"'{sent.Node.Value}' is already answered with '{SafeText.Clean(scrubber, words, ShownAnswerMax)}' by {SafeText.Clean(scrubber, taken.By, ShownAnswerMax)}; your answer was not used{(sent.Note is null || sameNote ? string.Empty : " and your note was not stored")}");
    }

    // why: a loop item's question waits in its batch's child workflow, whose id only the question knows (the batch size is known at run time)
    private async ValueTask<Result<string?>> ResolveBatch(GraphAnswer answer, long? expected, CancellationToken cancellationToken)
    {
        var batch = await asks.Batch(answer, cancellationToken).ConfigureAwait(false);
        if (!batch.IsError)
        {
            return batch;
        }

        // why: when the caller named the question version it saw and the loop item is no longer waiting, surface SND-HOME-017/018 rather than masking it as SND-GRAPH-130
        return batch.Error.Code == SindriErrors.GraphNotWaiting.Code && expected is { } expectedVersion
            && await asks.Moved(answer, expectedVersion, cancellationToken).ConfigureAwait(false) is { } stale
            ? stale
            : batch.Error;
    }

    private async ValueTask<Result<string>> Record(GraphAnswer answer, string given, LeaseGrant grant, int round)
    {
        var note = answer.Note is null ? null : scrubber.Scrub(answer.Note);
        var payload = new WorkflowAnsweredPayload(answer.Run, answer.Node, scrubber.Scrub(given), answer.By) { Item = answer.Item, Note = note };
        var entry = events.Entry(EventTypes.WorkflowAnswered, payload, QuestionAsks.RoundKey(EventTypes.WorkflowAnswered, answer, round));
        // why: the workflow already took the answer, so a client abort or stop signal must not cancel the local SQLite record or turn a delivered answer into SND-API-009
        var appended = await ledger.Append(entry, grant, CancellationToken.None).ConfigureAwait(false);
        return appended.IsError
            ? SindriErrors.ServiceFailed.With($"the workflow took the answer but the ledger could not record it: {appended.Error.Message}")
            : given;
    }

    /// <summary>The answer's words: exactly one of text and choice, not blank and not over the cap.</summary>
    private static Result<string> TextOf(GraphAnswer answer)
    {
        var text = string.IsNullOrWhiteSpace(answer.Text) ? null : answer.Text;
        var choice = string.IsNullOrWhiteSpace(answer.Choice) ? null : answer.Choice;
        if ((text ?? choice) is not { } given || (text is not null && choice is not null))
        {
            return SindriErrors.InvalidInput.With("an answer is exactly one of --text and --choice");
        }

        return given.Length > AnswerMax
            ? SindriErrors.InvalidInput.With($"the answer is {given.Length} characters long; the most is {AnswerMax}")
            : given;
    }

    /// <summary>The answer with its note settled, and its words; or why it can't be taken.</summary>
    private static Result<(GraphAnswer Answer, string Given)> Checked(GraphAnswer answer)
    {
        var given = TextOf(answer);
        if (given.IsError)
        {
            return given.Error;
        }

        var note = NoteOf(answer, given.Value);
        return note.IsError ? note.Error : (answer with { Note = note.Value }, given.Value);
    }

    /// <summary>The note the answer carries: null when it is blank, and refused when it is too long or too big to keep.</summary>
    private static Result<string?> NoteOf(GraphAnswer answer, string given)
    {
        if (string.IsNullOrWhiteSpace(answer.Note))
        {
            return (string?)null;
        }

        var note = answer.Note;
        if (note.Length > NoteMax)
        {
            return SindriErrors.InvalidInput.With(string.Create(CultureInfo.InvariantCulture, $"the note is {note.Length} characters long; the most is {NoteMax}"));
        }

        // why: a node's output is cut at 64 KB, and a cut output can't be read at all, the answer included
        var bytes = Encoding.UTF8.GetByteCount(AskOwnerBlock.Resolve([], given, answer.By, note).OutputJson());
        return bytes > NodeRunLimits.PayloadBytes
            ? SindriErrors.InvalidInput.With(string.Create(CultureInfo.InvariantCulture, $"the note is too big to keep: the answer would take {bytes} bytes and the most is {NodeRunLimits.PayloadBytes} (fix: shorten the note)"))
            : note;
    }

    /// <summary>Why the run takes no answer now (unknown, ended or not started), or null when it may.</summary>
    private async ValueTask<Error?> RunRefusal(GraphAnswer answer, CancellationToken cancellationToken)
    {
        var run = await runs.Get(answer.Run, cancellationToken).ConfigureAwait(false);
        if (run.IsError)
        {
            return run.Error;
        }

        return run.Value.Status is WorkflowRunStatus.Succeeded or WorkflowRunStatus.Failed or WorkflowRunStatus.Cancelled
            ? SindriErrors.GraphRunEnded.With($"the run '{answer.Run.Value}' already ended; there is nothing to answer")
            : run.Value.Status == WorkflowRunStatus.Queued
                ? SindriErrors.GraphNotWaiting.With($"the run '{answer.Run.Value}' is queued; it has asked nothing yet")
            : null;
    }

    // One checked answer on its way.
    private sealed record Send(GraphAnswer Answer, string Given, long? Expected, LeaseGrant Grant);
}
