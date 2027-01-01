using Aw.Kernel.Registration;
using Aw.Sindri.Core.Graph.Ids;

namespace Aw.Sindri.Features.Boards;

/// <summary>Where the pass over ended runs is in the ledger, for the life of the process (issue 5567): the first pass reads the ledger from its start, the next ones only what came after.</summary>
[AwService(AwServiceLifetime.Singleton)]
internal sealed class BoardRunPass : IDisposable
{
    // the runs going now that no binding started: a run whose start was not read is not in it, so it is looked up
    private readonly HashSet<WorkflowRunId> _others = [];

    /// <summary>One pass at a time.</summary>
    internal SemaphoreSlim Turn { get; } = new(1, 1);

    /// <summary>One run settled at a time, by the pass or by a run's finish.</summary>
    internal SemaphoreSlim Settling { get; } = new(1, 1);

    /// <summary>The last ledger sequence a pass read.</summary>
    internal long Cursor { get; set; }

    /// <summary>The runs that succeeded and have no recorded decision yet; a run whose settling failed stays here for the next pass.</summary>
    internal HashSet<WorkflowRunId> Pending { get; } = [];

    /// <summary>A run started.</summary>
    /// <param name="run">The run.</param>
    /// <param name="trigger">What started it, as its 'workflow.run.started' event holds it.</param>
    internal void Started(WorkflowRunId run, string? trigger)
    {
        if (BoardRunTrigger.IsAnother(trigger))
        {
            _ = _others.Add(run);
        }
    }

    /// <summary>A run ended on its own.</summary>
    /// <param name="run">The run.</param>
    /// <param name="succeeded">Whether it succeeded: only then is there something to settle.</param>
    internal void Ended(WorkflowRunId run, bool succeeded)
    {
        var settles = !_others.Remove(run);
        if (settles && succeeded)
        {
            _ = Pending.Add(run);
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        Turn.Dispose();
        Settling.Dispose();
    }
}
