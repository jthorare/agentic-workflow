namespace Aw.Sindri.Core.Remote;

/// <summary>
/// The open connections of paired devices, by device (boards PR 13, R5-03; model specs/tla/RemotePairing). A connection registers here BEFORE it re-reads
/// 'revoked_at IS NULL', and a revoke commits 'revoked_at' BEFORE it cancels here. So in every interleaving either the re-check sees the revoke, or the
/// revoke's cancel sees the registration: no connection of a revoked device keeps running. The other order (check, then register) leaves a window in which a
/// revoke cancels an empty registry and the connection then runs (gaps/CheckThenRegister.cfg).
/// </summary>
public sealed class RemoteConnections
{
    private readonly Lock _gate = new();
    private readonly HashSet<RemoteConnection> _open = [];
    private volatile bool _off;
    private int _pending;

    /// <summary>Gets a value indicating whether an off is under way, or ended without a record of it. The gate refuses every request then, whatever the ledger says.</summary>
    public bool Off => _off;

    /// <summary>Gets how many connections are open.</summary>
    public int Count
    {
        get
        {
            lock (_gate)
            {
                return _open.Count;
            }
        }
    }

    /// <summary>Registers a connection of <paramref name="device"/>. Call it before the revoked re-check, and dispose the result when the request ends.</summary>
    /// <param name="device">The device the token named.</param>
    /// <returns>The registration, whose token the request runs under.</returns>
    public RemoteConnection Register(DeviceId device)
    {
        var connection = new RemoteConnection(device, Remove);
        lock (_gate)
        {
            _ = _open.Add(connection);
        }

        return connection;
    }

    /// <summary>Cancels every open connection of a device. Call it after the revoke is committed.</summary>
    /// <param name="device">The revoked device.</param>
    /// <returns>How many connections were cancelled.</returns>
    public int Cancel(DeviceId device) => CancelWhere(c => c.Device == device);

    /// <summary>Gets a value indicating whether an off came in and hasn't ended. An 'on' or serve's start that has its turn meanwhile must not leave the port open.</summary>
    public bool OffPending
    {
        get
        {
            lock (_gate)
            {
                return _pending > 0;
            }
        }
    }

    /// <summary>
    /// An off came in: every request is refused from now on. Call it before <see cref="CancelAll"/>: the ledger still says on while the port closes, and a request that registers after that cancel reads
    /// the mark after it registered. Call <see cref="OffEnds"/> when the off is over, recorded or not.
    /// </summary>
    public void OffBegins()
    {
        lock (_gate)
        {
            _pending++;
            _off = true;
        }
    }

    /// <summary>The off is over. Requests stay refused until <see cref="TurnOn"/>.</summary>
    public void OffEnds()
    {
        lock (_gate)
        {
            _pending--;
        }
    }

    /// <summary>Takes requests again, once a 'sindri remote on' is recorded. Does nothing while an off waits for its turn.</summary>
    public void TurnOn()
    {
        lock (_gate)
        {
            _off = _pending > 0;
        }
    }

    /// <summary>Cancels every open connection ('sindri remote off').</summary>
    /// <returns>How many connections were cancelled.</returns>
    public int CancelAll() => CancelWhere(static _ => true);

    // why: the snapshot is taken under the lock, so a registration either is in it or happened after the caller's commit; the cancels run outside the lock because a cancel runs the request's callbacks
    private int CancelWhere(Func<RemoteConnection, bool> which)
    {
        RemoteConnection[] hit;
        lock (_gate)
        {
            hit = [.. _open.Where(which)];
        }

        foreach (var connection in hit)
        {
            connection.Cancel();
        }

        return hit.Length;
    }

    private void Remove(RemoteConnection connection)
    {
        lock (_gate)
        {
            _ = _open.Remove(connection);
        }
    }
}
