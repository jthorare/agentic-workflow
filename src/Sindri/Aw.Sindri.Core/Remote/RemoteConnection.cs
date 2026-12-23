namespace Aw.Sindri.Core.Remote;

/// <summary>One open request or socket of a paired device, as <see cref="RemoteConnections"/> holds it. Dispose it when the request ends.</summary>
public sealed class RemoteConnection : IDisposable
{
    private readonly CancellationTokenSource _source = new();
    private readonly Action<RemoteConnection> _remove;

    internal RemoteConnection(DeviceId device, Action<RemoteConnection> remove)
    {
        Device = device;
        _remove = remove;
        Token = _source.Token;
    }

    /// <summary>Gets the device.</summary>
    internal DeviceId Device { get; }

    /// <summary>Gets the token that is cancelled when the device is revoked or remote access is turned off.</summary>
    public CancellationToken Token { get; }

    /// <inheritdoc/>
    public void Dispose()
    {
        _remove(this);
        _source.Dispose();
    }

    // why: a revoke may hold a snapshot that still names a connection whose request just ended; cancelling that one is a no-op, not a failure
    internal void Cancel()
    {
        try
        {
            _source.Cancel();
        }
        catch (ObjectDisposedException)
        {
            // the request ended between the snapshot and the cancel
        }
        catch (AggregateException)
        {
            // why: the token is cancelled already; a callback that threw must not stop the next connection from being cancelled
        }
    }
}
