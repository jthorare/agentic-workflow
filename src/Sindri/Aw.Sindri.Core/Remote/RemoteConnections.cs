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
