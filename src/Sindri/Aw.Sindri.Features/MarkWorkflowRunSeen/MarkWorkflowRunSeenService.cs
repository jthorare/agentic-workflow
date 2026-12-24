using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Graph.Runs;

namespace Aw.Sindri.Features.MarkWorkflowRunSeen;

/// <summary>
/// The owner has seen a run: a failed live run is marked seen so its Home row clears (Home spec 2026-11-12 §3.2, E1), and any run's notes leave Needs you (issue 5368).
/// The notes are cleared by a ledger event, so a views rebuild clears them again. A person's write: a session is refused (SND-AUTH-002). A run with neither is left alone
/// and answers ok; an unknown run is SND-GRAPH-101.
/// </summary>
/// <param name="runs">The run store.</param>
/// <param name="callers">The current caller.</param>
/// <param name="clock">The clock the mark's time comes from.</param>
/// <param name="notes">Clears the run's notes.</param>
internal sealed class MarkWorkflowRunSeenService(IWorkflowRunStore runs, ICallerContextAccessor callers, TimeProvider clock, WorkflowRunNotes notes) : IService<MarkWorkflowRunSeenRequest, MarkWorkflowRunSeenResponse>
{
    public async ValueTask<Result<MarkWorkflowRunSeenResponse>> Handle(MarkWorkflowRunSeenRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (callers.Current is not { Class: CallerClass.Human or CallerClass.Session or CallerClass.Service } caller)
        {
            return SindriErrors.AuthRefused.With("Marking a run seen is the owner's to do; a session can't (fix: ask the owner to open the run)");
        }

        var run = await runs.Get(request.Run, cancellationToken).ConfigureAwait(false);
        if (run.IsError)
        {
            return run.Error;
        }

        // why: the failed mark goes first, so a notes clear that is refused leaves it standing and the retry does the rest
        var marked = await MarkFailed(run.Value, cancellationToken).ConfigureAwait(false);
        if (marked.IsError)
        {
            return marked.Error;
        }

        var cleared = await notes.Clear(request.Run, caller.Actor, cancellationToken).ConfigureAwait(false);
        return cleared.IsError ? cleared.Error : new MarkWorkflowRunSeenResponse(request.Run, marked.Value || cleared.Value);
    }

    /// <summary>Marks a failed live run seen: true when it is one. Any other run (a succeeded one, a test run) is never on Home.</summary>
    private async ValueTask<Result<bool>> MarkFailed(WorkflowRun run, CancellationToken cancellationToken)
    {
        if (run.Status != WorkflowRunStatus.Failed || !string.Equals(run.Mode, WorkflowRunMode.Live, StringComparison.Ordinal))
        {
            return false;
        }

        var marked = await runs.MarkSeen(run.Id, clock.GetUtcNow(), cancellationToken).ConfigureAwait(false);
        return marked.IsError ? marked.Error : true;
    }
}
