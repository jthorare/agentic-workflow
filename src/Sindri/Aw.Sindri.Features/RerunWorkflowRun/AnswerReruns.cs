using Aw.Kernel;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Ledger;

namespace Aw.Sindri.Features.RerunWorkflowRun;

/// <summary>
/// The re-runs answers ask for (#6370). The pass finds its runs in the ledger's 'workflow.run.finished' events and looks seven days back, so a run that ended long ago is never
/// started again, also when nothing says any more what became of it.
/// </summary>
/// <param name="questions">What one run's answers ask for.</param>
/// <param name="starter">Starts each, once.</param>
/// <param name="pass">What the pass keeps.</param>
/// <param name="ledger">The ended runs.</param>
/// <param name="events">Reads an event's payload.</param>
/// <param name="clock">Says how old an event is.</param>
internal sealed class AnswerReruns(AnswerRerunQuestions questions, AnswerRerunStarter starter, AnswerRerunPass pass, ILedgerStore ledger, EventFactory events, TimeProvider clock) : IAnswerReruns
{
    private const int PageSize = 500;
    private static readonly TimeSpan _lookBack = TimeSpan.FromDays(7);

    /// <inheritdoc />
    public async ValueTask<Result<bool>> Start(WorkflowRunId run, CancellationToken cancellationToken)
    {
        var due = await questions.Due(run, cancellationToken).ConfigureAwait(false);
        if (due.IsError)
        {
            return due.Error;
        }

        var any = false;
        Error? failed = null;
        foreach (var one in due.Value)
        {
            var started = await starter.Start(one, cancellationToken).ConfigureAwait(false);
            if (started.IsError)
            {
                failed ??= started.Error;
                continue;
            }

            any |= started.Value;
        }

        return failed is { } error ? error : any;
    }

    /// <inheritdoc />
    public async ValueTask<Result<int>> StartEnded(CancellationToken cancellationToken)
    {
        var read = await Read(cancellationToken).ConfigureAwait(false);
        if (read.IsError)
        {
            return read.Error;
        }

        var count = 0;
        Error? failed = null;
        foreach (var run in pass.Pending.ToList())
        {
            var started = await Start(run, cancellationToken).ConfigureAwait(false);
            if (started.IsError)
            {
                failed ??= started.Error;   // why: one run that can't be started now must not hold up the others; it stays pending
                continue;
            }

            _ = pass.Pending.Remove(run);
            count += started.Value ? 1 : 0;
        }

        return failed is { } error ? error : count;
    }

    private async ValueTask<Result<Unit>> Read(CancellationToken cancellationToken)
    {
        var oldest = clock.GetUtcNow() - _lookBack;
        while (true)
        {
            var page = await ledger.ReadAfter(pass.Cursor, PageSize, cancellationToken).ConfigureAwait(false);
            if (page.IsError)
            {
                return page.Error;
            }

            foreach (var recorded in page.Value)
            {
                if (recorded.Envelope.OccurredAt >= oldest && Succeeded(recorded) is { } run)
                {
                    _ = pass.Pending.Add(run);
                }

                pass.Cursor = recorded.Sequence;
            }

            if (page.Value.Count < PageSize)
            {
                return Unit.Value;
            }
        }
    }

    // the run of a 'workflow.run.finished' event of a run that succeeded
    private WorkflowRunId? Succeeded(LedgerEvent recorded) =>
        string.Equals(recorded.Envelope.Type, EventTypes.WorkflowRunFinished, StringComparison.Ordinal)
        && events.Payload<WorkflowRunFinishedPayload>(recorded) is { IsSuccess: true, Value: { } ended }
        && string.Equals(ended.Status, RunWords.Of(WorkflowRunStatus.Succeeded), StringComparison.Ordinal)
            ? ended.RunId
            : null;
}
