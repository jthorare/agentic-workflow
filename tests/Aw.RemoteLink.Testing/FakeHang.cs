namespace Aw.RemoteLink.Testing;

/// <summary>A tunnel that says nothing until the test says what it does, as a session does whose network is gone.</summary>
public sealed class FakeHang
{
    private readonly TaskCompletionSource _asked = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource<bool> _end = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>Gets a task that completes when the call waits.</summary>
    public Task Asked => FakeStepGate.Bounded(_asked.Task, "the call that should hang was not made within 5 s");

    /// <summary>Gets a value indicating whether the caller gave the call up.</summary>
    public bool Cancelled { get; private set; }

    /// <summary>The tunnel answers after all.</summary>
    public void Answers() => _ = _end.TrySetResult(true);

    /// <summary>The call ends with no answer.</summary>
    public void Silent() => _ = _end.TrySetResult(false);

    internal async ValueTask<bool> Wait(CancellationToken cancellationToken)
    {
        _ = _asked.TrySetResult();
        try
        {
            return await _end.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            Cancelled = true;
            throw;
        }
    }
}
