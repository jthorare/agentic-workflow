using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.PhonePush;
using Aw.Sindri.Core.Remote;

namespace Aw.Sindri.Features.RemoteAccess;

/// <summary>
/// Serve's start, 'remote on' and 'remote off', one at a time. Each changes two things, the record and the port, and two of them mixed could leave the port open after an
/// off (model: specs/tla/RemoteSwitch). Serve's start is no command, and an off doesn't wait for the command gate, so only the turn keeps them apart. Once its turn came, an
/// on or an off runs to its end even when its caller hangs up.
/// </summary>
/// <param name="store">Where the state is kept.</param>
/// <param name="listener">The remote port.</param>
/// <param name="connections">The open remote connections.</param>
/// <param name="sends">The notifications on their way to the phones; an off ends them before it records.</param>
internal sealed class RemoteSwitch(IPairedDeviceStore store, IRemoteListener listener, RemoteConnections connections, IPhoneSends sends) : IDisposable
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
                // why: the start is over, so a closed port is not still opening. An open one stays: an 'on' that had its turn first opened it
                if (!listener.Listening)
                {
                    _ = await listener.Close(cancellationToken).ConfigureAwait(false);
                }

                return state.Error;
            }

            // why: an off that came before this start counts, also when it could not be recorded. A port that stays closed is closed, so it isn't read as opening
            return state.Value.Enabled && !connections.Off
                ? await Open(cancellationToken).ConfigureAwait(false)
                : await listener.Close(cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _ = _turn.Release();
        }
    }

    /// <summary>Opens the port, then records on. When the record can't be written, a port this call opened is closed again.</summary>
    /// <param name="actor">Who asked.</param>
    /// <param name="cancellationToken">Ends the wait for its turn, and nothing after that.</param>
    /// <returns>Success, or why it isn't on.</returns>
    internal async ValueTask<Result<Unit>> On(string actor, CancellationToken cancellationToken)
    {
        await _turn.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var wasListening = listener.Listening;
            var opened = await Open(CancellationToken.None).ConfigureAwait(false);
            if (opened.IsError)
            {
                return opened;
            }

            var written = await store.SetEnabled(enabled: true, actor, CancellationToken.None).ConfigureAwait(false);
            if (written.IsError)
            {
                // why: a port that was open before this call has connected devices and is still recorded as on
                if (!wasListening)
                {
                    _ = await listener.Close(CancellationToken.None).ConfigureAwait(false);
                }

                return written.Error;
            }

            connections.TurnOn();
            return Unit.Value;
        }
        finally
        {
            _ = _turn.Release();
        }
    }

    /// <summary>
    /// Refuses every remote request, cancels the open ones and closes the port, then records off. The port comes first: whoever types off may have just lost a phone, and the record can wait 10 seconds for a locked
    /// ledger. An on or a start that has the turn may be waiting for that same ledger, so then the port is closed before this off's turn too, and again in its turn: the call it waited for may have opened it
    /// meanwhile. It takes no cancellation: an off that was asked for happens.
    /// </summary>
    /// <param name="actor">Who asked.</param>
    /// <returns>Success once nothing listens on the port and that is recorded; otherwise why the port isn't closed, or why it isn't recorded.</returns>
    internal async ValueTask<Result<Unit>> Off(string actor)
    {
        connections.OffBegins();
        var held = false;
        try
        {
            var ending = sends.StopAll(CancellationToken.None);   // at once, not after the turn or the record, which can each wait for a locked ledger
            held = await _turn.WaitAsync(TimeSpan.Zero, CancellationToken.None).ConfigureAwait(false);
            if (!held)
            {
                _ = await Shut().ConfigureAwait(false);
                await _turn.WaitAsync(CancellationToken.None).ConfigureAwait(false);
                held = true;
            }

            var closed = await Shut().ConfigureAwait(false);
            await ending.ConfigureAwait(false);
            var written = await store.SetEnabled(enabled: false, actor, CancellationToken.None).ConfigureAwait(false);
            return (closed.IsError, written.IsError) switch
            {
                (_, false) => closed,
                (false, true) => written.Error with { Message = written.Error.Message + " (the remote port is closed now, but that isn't recorded, so the next start opens the port again; fix: run 'sindri remote off' again once the ledger can be written)" },
                (true, true) => written.Error with { Message = $"{written.Error.Message} (remote access is still on, and its port didn't close: {closed.Error.Message})" },
            };
        }
        finally
        {
            connections.OffEnds();   // before the turn goes on, so the next 'on' isn't refused for an off that is over
            if (held)
            {
                _ = _turn.Release();
            }
        }
    }

    // Opens the port, and closes it at once when an off came in meanwhile: that off closed the port before this bound it, and its own turn may be 10 seconds away behind a locked ledger.
    private async ValueTask<Result<Unit>> Open(CancellationToken cancellationToken)
    {
        if (!connections.OffPending)
        {
            var opened = await listener.Open(cancellationToken).ConfigureAwait(false);
            if (opened.IsError || !connections.OffPending)
            {
                return opened;
            }

            _ = await listener.Close(CancellationToken.None).ConfigureAwait(false);
        }

        return SindriErrors.RemoteOff.With("a 'sindri remote off' came in while the port was opening, so it stays closed (fix: run 'sindri remote on' if you want it open)");
    }

    private async ValueTask<Result<Unit>> Shut()
    {
        _ = connections.CancelAll();
        return await listener.Close(CancellationToken.None).ConfigureAwait(false);
    }
}
