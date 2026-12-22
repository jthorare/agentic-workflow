using Aw.RemoteLink.Core;

namespace Aw.RemoteLink.Testing;

/// <summary>A forward of the fake transport.</summary>
public sealed class FakeSshForward(FakeSshTransport transport, int localPort) : ISshForward
{
    /// <inheritdoc />
    public int LocalPort { get; } = localPort;

    /// <summary>Gets a value indicating whether a dispose was started.</summary>
    public bool Disposed { get; private set; }

    /// <inheritdoc />
    public ValueTask DisposeAsync()
    {
        Disposed = true;
        transport.CountForwardDisposed();
        return transport.HangOnDispose ? new ValueTask(new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously).Task) : ValueTask.CompletedTask;
    }
}
