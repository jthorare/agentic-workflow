using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Testing.Boards;

/// <summary>The in-memory <see cref="ICardRuns"/>: the runs a test added, found by the card their trigger names. Passes <see cref="CardRunsContract"/>.</summary>
public sealed class FakeCardRuns : ICardRuns
{
    private readonly Lock _gate = new();
    private readonly List<WorkflowRun> _runs = [];
    private readonly List<(WorkflowRunId Run, string By)> _cancelled = [];

    /// <summary>Gets the cancels delivered, in order, with who asked.</summary>
    public IReadOnlyList<(WorkflowRunId Run, string By)> Cancelled
    {
        get
        {
            lock (_gate)
            {
                return [.. _cancelled];
            }
        }
    }

    /// <summary>Gets the runs whose cancel fails, with the error it fails with.</summary>
    public IDictionary<WorkflowRunId, Error> Failing { get; } = new Dictionary<WorkflowRunId, Error>();

    /// <summary>Gets or sets an error <see cref="Active"/> answers with instead of the runs; null lists them.</summary>
    public Error? ActiveFault { get; set; }

    /// <summary>Adds a run.</summary>
    /// <param name="run">The run; its trigger names its card.</param>
    public void Add(WorkflowRun run)
    {
        ArgumentNullException.ThrowIfNull(run);
        lock (_gate)
        {
            _runs.Add(run);
        }
    }

    /// <inheritdoc/>
    public ValueTask<Result<IReadOnlyList<WorkflowRun>>> Active(BoardCardId card, CancellationToken cancellationToken)
    {
        if (ActiveFault is { } fault)
        {
            return ValueTask.FromResult<Result<IReadOnlyList<WorkflowRun>>>(fault);
        }

        lock (_gate)
        {
            return ValueTask.FromResult<Result<IReadOnlyList<WorkflowRun>>>(
                _runs.Where(r => InFlight(r) && CardBoundRun.CardOf(r.Trigger) is { } bound && bound == card).ToList());
        }
    }

    /// <inheritdoc/>
    public ValueTask<Result<Unit>> Cancel(WorkflowRunId run, string by, CancellationToken cancellationToken)
    {
        if (Failing.TryGetValue(run, out var error))
        {
            return ValueTask.FromResult<Result<Unit>>(error);
        }

        lock (_gate)
        {
            var at = _runs.FindIndex(r => r.Id == run);
            if (at < 0)
            {
                return ValueTask.FromResult<Result<Unit>>(SindriErrors.GraphRunNotFound.With($"no run '{run.Value}'"));
            }

            if (InFlight(_runs[at]))
            {
                _runs[at] = _runs[at] with { Status = WorkflowRunStatus.Cancelled };
                _cancelled.Add((run, by));
            }

            return ValueTask.FromResult<Result<Unit>>(Unit.Value);
        }
    }

    private static bool InFlight(WorkflowRun run) => run.Status is WorkflowRunStatus.Queued or WorkflowRunStatus.Running or WorkflowRunStatus.Waiting;

    /// <inheritdoc/>
    public ValueTask<Result<Unit>> CancelQueued(WorkflowRunId run, string by, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            if (_runs.Exists(r => r.Id == run && r.Status is WorkflowRunStatus.Running or WorkflowRunStatus.Waiting))
            {
                return ValueTask.FromResult<Result<Unit>>(Unit.Value);
            }
        }

        return Cancel(run, by, cancellationToken);
    }
}
