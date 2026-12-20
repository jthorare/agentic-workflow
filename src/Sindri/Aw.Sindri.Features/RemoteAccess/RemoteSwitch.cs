using Aw.Kernel;
using Aw.Sindri.Core.Remote;

namespace Aw.Sindri.Features.RemoteAccess;

/// <summary>
/// Serve's start, 'remote on' and 'remote off', one at a time. Each changes two things, the record and the port, and two of them mixed could leave the port open after an
/// off (model: specs/tla/RemoteSwitch). The command gate already keeps an on and an off apart, but serve's start is no command and doesn't pass it. Once its turn came, an
/// on or an off runs to its end even when its caller hangs up.
/// </summary>
/// <param name="store">Where the state is kept.</param>
/// <param name="listener">The remote port.</param>
/// <param name="connections">The open remote connections.</param>
internal sealed class RemoteSwitch(IPairedDeviceStore store, IRemoteListener listener, RemoteConnections connections) : IDisposable
{
    private readonly SemaphoreSlim _turn = new(1, 1);

    public void Dispose() => _turn.Dispose();

    /// <summary>Opens the port when remote access is recorded as on.</summary>
    /// <param name="cancellationToken">Serve is stopping.</param>
    /// <returns>Success, also when it is recorded as off; otherwise why the port stayed closed.</returns>
    internal async ValueTask<Result<Unit>> Start(CancellationToken cancellationToken)
    {
        await _turn.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var state = await store.State(cancellationToken).ConfigureAwait(false);
            if (state.IsError)
            {
                return state.Error;
            }

            return state.Value.Enabled ? await listener.Open(cancellationToken).ConfigureAwait(false) : Unit.Value;
        }
        finally
        {
            _ = _turn.Release();
        }
    }

    /// <summary>Opens the port, then records on. When the record can't be written, the port is closed again.</summary>
    /// <param name="actor">Who asked.</param>
    /// <param name="cancellationToken">Ends the wait for its turn, and nothing after that.</param>
    /// <returns>Success, or why it isn't on.</returns>
    internal async ValueTask<Result<Unit>> On(string actor, CancellationToken cancellationToken)
    {
        await _turn.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var opened = await listener.Open(CancellationToken.None).ConfigureAwait(false);
            if (opened.IsError)
            {
                return opened;
            }

            var written = await store.SetEnabled(enabled: true, actor, CancellationToken.None).ConfigureAwait(false);
            if (written.IsError)
            {
                _ = await listener.Close(CancellationToken.None).ConfigureAwait(false);
                return written.Error;
            }

            return Unit.Value;
        }
        finally
        {
            _ = _turn.Release();
        }
    }

    /// <summary>
    /// Records off, then closes the port and cancels every open remote connection. The record comes first, like a revoke: the gate reads it for each request, so a
    /// request that slips in before the port closes is refused, and one already running is cancelled. When the record can't be written, the port closes all the same. It takes no cancellation: an off that was asked for happens.
    /// </summary>
    /// <param name="actor">Who asked.</param>
    /// <returns>Success once nothing listens on the port and that is recorded; otherwise why the port isn't closed, or why it isn't recorded.</returns>
    internal async ValueTask<Result<Unit>> Off(string actor)
    {
        await _turn.WaitAsync(CancellationToken.None).ConfigureAwait(false);
        try
        {
            var written = await store.SetEnabled(enabled: false, actor, CancellationToken.None).ConfigureAwait(false);
            _ = connections.CancelAll();
            var closed = await listener.Close(CancellationToken.None).ConfigureAwait(false);
            _ = connections.CancelAll();   // a request accepted while the port was closing
            return closed.IsError || written.IsSuccess
                ? closed
                : written.Error with { Message = written.Error.Message + " (the remote port is closed now, but that isn't recorded, so the next start opens the port again; fix: run 'sindri remote off' again once the ledger can be written)" };
        }
        finally
        {
            _ = _turn.Release();
        }
    }
}
