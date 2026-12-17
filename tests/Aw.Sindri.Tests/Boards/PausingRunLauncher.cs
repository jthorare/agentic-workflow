using System.Collections.Concurrent;
using Aw.Kernel;
using Aw.Sindri.Core.Graph.Runs;

namespace Aw.Sindri.Tests.Boards;

/// <summary>
/// An <see cref="IGraphRunLauncher"/> for the card gate's races: it starts nothing, remembers what it was asked to start, can hold one launch open (the start then sits inside the
/// card's lock) or fail one, and asks a probe at each launch (the tests record the card's hands-off flag there).
/// </summary>
internal sealed class PausingRunLauncher : IGraphRunLauncher
{
    private readonly ConcurrentQueue<WorkflowRun> _launched = new();
    private (TaskCompletionSource Entered, TaskCompletionSource Release)? _next;

    /// <summary>The runs it was asked to start, in order.</summary>
    public IReadOnlyList<WorkflowRun> Launched => [.. _launched];

    /// <summary>Gets or sets what runs at each launch, before the run counts as launched.</summary>
    public Func<WorkflowRun, Task>? Probe { get; set; }

    /// <summary>Gets or sets the error the next launch ends with; that launch clears it.</summary>
    public Error? FailNext { get; set; }

    /// <summary>Holds the next launch open.</summary>
    /// <returns>A task that ends when the launch began, and the call that lets it finish.</returns>
    public (Task Entered, Action Release) PauseNext()
    {
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _next = (entered, release);
        return (entered.Task, () => release.SetResult());
    }

    public async ValueTask<Result<bool>> Launch(WorkflowRun run, CancellationToken cancellationToken)
    {
        if (Probe is { } probe)
        {
            await probe(run);
        }

        _launched.Enqueue(run);
        if (_next is { } held)
        {
            _next = null;
            held.Entered.SetResult();
            await held.Release.Task;
        }

        if (FailNext is { } error)
        {
            FailNext = null;
            return error;
        }

        return true;
    }
}
