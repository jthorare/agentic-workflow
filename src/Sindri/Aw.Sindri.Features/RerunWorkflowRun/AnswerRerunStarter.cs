using Aw.Kernel;
using Aw.Kernel.Ids;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Ledger;
using Aw.Sindri.Core.Remote;

namespace Aw.Sindri.Features.RerunWorkflowRun;

/// <summary>
/// Starts one re-run an answer asks for, at most once. It holds the command gate, as a hand re-run does, and starts nothing when the run already has a re-run from that step.
/// The re-run is made as whoever answered, so a session gets the guards of its own hand re-run. A refusal posts one note on the ended run, whose ledger key stops a second try;
/// an error that may pass is returned, for the pass to try again.
/// </summary>
/// <param name="gate">The command gate.</param>
/// <param name="runs">Finds the re-runs there already are.</param>
/// <param name="rerun">The hand re-run's service; the gate it normally runs behind is taken here.</param>
/// <param name="callers">Takes the answerer as the caller, for the service's guards.</param>
/// <param name="notify">Posts the note of a start that does not happen.</param>
/// <param name="ledger">Says whether that note was posted.</param>
/// <param name="ids">The caller's ids.</param>
internal sealed class AnswerRerunStarter(ICommandGate gate, IWorkflowRunStore runs, RerunWorkflowRunService rerun, ICallerContextAccessor callers, INotifyPort notify, ILedgerStore ledger, IIdGenerator ids)
{
    private const int Page = 200;

    internal async ValueTask<Result<bool>> Start(DueRerun due, CancellationToken cancellationToken)
    {
        using var hold = await gate.Enter(cancellationToken).ConfigureAwait(false);
        if (hold is null)
        {
            return SindriErrors.CommandBusy.With("another command held the command gate for 5 s");
        }

        var dealt = await Dealt(due, cancellationToken).ConfigureAwait(false);
        if (dealt.IsError || dealt.Value)
        {
            return dealt.IsError ? dealt.Error : false;
        }

        // why: the new run asks again; were any caller's answer enough, an agent that answers the same way would spend a run each round with no end
        var phone = Phone(due.By);
        // the home Mate is an agent, though its actor reads as a person's
        var person = due.By.StartsWith("human:", StringComparison.Ordinal) && !string.Equals(due.By, "human:mate", StringComparison.Ordinal);
        if (phone is null && !person)
        {
            return await Note(due, "no new run starts by itself", $"Only a person's answer starts one. To start it, run: {Command(due)}", cancellationToken).ConfigureAwait(false);
        }

        var started = await AsAnswerer(due, phone, cancellationToken).ConfigureAwait(false);
        if (started.IsError)
        {
            return await Refused(due, started.Error, cancellationToken).ConfigureAwait(false);
        }

        // why: a skipped start stored nothing, so it is tried again when the run in flight has ended
        return string.Equals(started.Value.Status, "skipped", StringComparison.Ordinal)
            ? SindriErrors.CommandBusy.With($"another run of the workflow is in flight, so the re-run of '{due.Source.Id.Value}' waits")
            : true;
    }

    // why: a note of a refused start, or a re-run from the step (by hand or by this), and there is nothing more to do
    private async ValueTask<Result<bool>> Dealt(DueRerun due, CancellationToken cancellationToken)
    {
        var noted = await ledger.ByKey($"{EventTypes.WorkflowNotify}:{due.Source.Id.Value}:{due.Question.Value}", cancellationToken).ConfigureAwait(false);
        if (noted.IsError || noted.Value is not null)
        {
            return noted.IsError ? noted.Error : true;
        }

        return await HasRerun(due, cancellationToken).ConfigureAwait(false);
    }

    private async ValueTask<Result<bool>> HasRerun(DueRerun due, CancellationToken cancellationToken)
    {
        var after = new WorkflowRunQuery([], due.Source.StartedAt, Until: null, Before: null);
        for (var offset = 0; ; offset += Page)
        {
            var listed = await runs.Find(due.Source.WorkflowId, after, offset, Page, cancellationToken).ConfigureAwait(false);
            if (listed.IsError)
            {
                return listed.Error;
            }

            if (listed.Value.Any(r => RerunTrigger.IsRerun(r, due.Source.Id, due.From)))
            {
                return true;
            }

            if (listed.Value.Count < Page)
            {
                return false;
            }
        }
    }

    // the paired device of a 'remote:dev_…' answer; a pairing in progress has none
    private static DeviceId? Phone(string by) =>
        by.StartsWith("remote:", StringComparison.Ordinal) && DeviceId.TryFrom(by["remote:".Length..], out var device) ? device : null;

    // why: there is no ambient caller here, and none would mean no guard, so the service's guards take the person who answered
    private async ValueTask<Result<RerunWorkflowRunResponse>> AsAnswerer(DueRerun due, DeviceId? phone, CancellationToken cancellationToken)
    {
        var kind = phone is null ? CallerClass.Human : CallerClass.RemoteHuman;
        using var caller = callers.Enter(new CallerContext(kind, Terminal: false, due.By, ids.New<CommandId>(), ids.New<CorrelationId>(), Repo: null) { RemoteDevice = phone });
        return await rerun.Handle(new RerunWorkflowRunRequest(due.Source.Id, due.From, due.Input, due.By), cancellationToken).ConfigureAwait(false);
    }

    // why: a busy store, a missing lease or engine, a launch not yet on record and a taken run number can all be different a minute later
    private static bool MayPass(Error error) =>
        error.Kind == ErrorKind.Unavailable
        || string.Equals(error.Code, SindriErrors.LaunchNotFound.Code, StringComparison.Ordinal)
        || string.Equals(error.Code, SindriErrors.GraphRunIdTaken.Code, StringComparison.Ordinal);

    private async ValueTask<Result<bool>> Refused(DueRerun due, Error error, CancellationToken cancellationToken)
    {
        if (MayPass(error))
        {
            return error;
        }

        // why: a launch that failed after the run was recorded leaves that run, which shows as failed by itself
        var there = await HasRerun(due, cancellationToken).ConfigureAwait(false);
        if (there.IsError || there.Value)
        {
            return there.IsError ? there.Error : false;
        }

        return await Note(due, "but the new run did not start", $"Run: {Command(due)} Refused: {error.Code} {error.Message}", cancellationToken).ConfigureAwait(false);
    }

    // why: the command comes first in a body, because the row cuts a long one
    private static string Command(DueRerun due) =>
        $"sindri wf rerun {due.Source.Id.Value} --from {due.From} --input '{{\"plan\":\"<the earlier plan>\",\"reason\":\"<your note, stored on step {due.Question.Value}>\"}}'";

    // one Needs-you line for the run and the question; its ledger key also stops another try
    private async ValueTask<Result<bool>> Note(DueRerun due, string title, string body, CancellationToken cancellationToken)
    {
        var posted = await notify.Post(new NotifySource(due.Source.Id, due.Question, Item: null), $"The answer was '{due.Answer}', {title}", body, cancellationToken).ConfigureAwait(false);
        return posted.IsError ? posted.Error : false;
    }
}
