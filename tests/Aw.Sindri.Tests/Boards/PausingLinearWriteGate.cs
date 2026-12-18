using Aw.Kernel;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Features.LinearIssues;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.Boards;

/// <summary>
/// The Linear write grant for the move's races: it can hold one write open (the move then sits inside the card's lock, before Linear is read), and it remembers who asked.
/// </summary>
/// <param name="callers">Says who is asking.</param>
internal sealed class PausingLinearWriteGate(ICallerContextAccessor callers) : ILinearWriteGate
{
    private FakeLinearWriteGate _grant = new();
    private (TaskCompletionSource Entered, TaskCompletionSource Release)? _next;

    /// <summary>The class of each caller that asked, in order.</summary>
    internal List<CallerClass?> Callers { get; } = [];

    /// <summary>Turns writes off with <paramref name="code"/>.</summary>
    internal void Off(string code) => _ = _grant.Off(code);

    /// <summary>Turns writes back on.</summary>
    internal void On() => _grant = new();

    /// <summary>Holds the next write open.</summary>
    /// <returns>A task that ends when the write began, and the call that lets it go on.</returns>
    internal (Task Entered, Action Release) PauseNext()
    {
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _next = (entered, release);
        return (entered.Task, release.SetResult);
    }

    public async ValueTask<Error?> Refusal(string teamKey, CancellationToken cancellationToken)
    {
        Callers.Add(callers.Current?.Class);
        if (_next is { } held)
        {
            _next = null;
            held.Entered.SetResult();
            await held.Release.Task;
        }

        return await _grant.Refusal(teamKey, cancellationToken);
    }
}
