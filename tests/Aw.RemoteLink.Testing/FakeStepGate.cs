using Xunit;

namespace Aw.RemoteLink.Testing;

/// <summary>Holds a fake's call at one step until the test lets it go or cancels it. Nothing waits on a clock.</summary>
public sealed class FakeStepGate
{
    private readonly Lock _lock = new();
    private readonly Dictionary<FakeStep, Hold> _holds = [];
    private readonly Dictionary<FakeStep, int> _seen = [];

    /// <summary>Makes the step stand still: the call after the first <paramref name="skip"/> calls waits.</summary>
    /// <param name="step">The step.</param>
    /// <param name="skip">How many calls pass before one waits.</param>
    /// <param name="once">True when only that one call waits and those after it pass.</param>
    public void PauseAt(FakeStep step, int skip = 0, bool once = false)
    {
        lock (_lock)
        {
            _holds[step] = new Hold(skip, once);
        }
    }

    /// <summary>Gets a task that completes when a call waits at the step. It fails after 5 s, so a call that never comes fails one test and hangs no run.</summary>
    /// <param name="step">The step.</param>
    /// <returns>The task.</returns>
    public Task Reached(FakeStep step)
    {
        lock (_lock)
        {
            return _holds.TryGetValue(step, out var hold)
                ? Bounded(hold.Reached.Task, $"no call reached the paused step {step} within 5 s")
                : Task.FromException(new InvalidOperationException($"{step} is not paused"));
        }
    }

    // For a wait on a signal that a fault can take away.
    internal static async Task Bounded(Task signal, string lost)
    {
        try
        {
            await signal.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken).ConfigureAwait(false);
        }
        catch (TimeoutException late)
        {
            throw new InvalidOperationException(lost, late);
        }
    }

    /// <summary>Lets the call that waits at the step go on, and stops pausing the step.</summary>
    /// <param name="step">The step.</param>
    public void Release(FakeStep step)
    {
        lock (_lock)
        {
            if (_holds.Remove(step, out var hold))
            {
                _ = hold.Go.TrySetResult();
            }
        }
    }

    /// <summary>Called by a fake at a step: waits when the step is paused, and ends with the token's cancellation.</summary>
    /// <param name="step">The step.</param>
    /// <param name="cancellationToken">Ends the wait.</param>
    /// <returns>A task that completes when the call may go on.</returns>
    public async ValueTask Pass(FakeStep step, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Hold? hold;
        lock (_lock)
        {
            var count = _seen.GetValueOrDefault(step) + 1;
            _seen[step] = count;
            hold = _holds.GetValueOrDefault(step);
            if (hold is null || count <= hold.Skip || (hold.Once && count > hold.Skip + 1))
            {
                return;
            }
        }

        _ = hold.Reached.TrySetResult();
        await hold.Go.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
    }

    private sealed class Hold(int skip, bool once)
    {
        public int Skip { get; } = skip;

        public bool Once { get; } = once;

        public TaskCompletionSource Reached { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public TaskCompletionSource Go { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    }
}
