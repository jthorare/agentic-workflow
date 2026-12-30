using System.Net.Sockets;

namespace Aw.Sindri.Infrastructure.Workshop.Proxy;

internal sealed class SocketTracker
{
    private readonly Lock _gate = new();
    private readonly Dictionary<long, TcpClient> _sockets = [];
    private readonly HashSet<Task> _tasks = [];
    private long _nextId;
    private bool _closed;

    internal long TrackSocket(TcpClient client)
    {
        lock (_gate)
        {
            if (_closed)
            {
                client.Dispose();
                return 0;
            }

            var id = ++_nextId;
            _sockets[id] = client;
            return id;
        }
    }

    internal void ReleaseSocket(long id)
    {
        if (id == 0)
        {
            return;
        }

        lock (_gate)
        {
            _ = _sockets.Remove(id);
        }
    }

    internal void RunTracked(Func<Task> work)
    {
        Task? running = null;
        var completed = false;
        running = Task.Run(async () =>
        {
            try
            {
                await work().ConfigureAwait(false);
            }
            finally
            {
                lock (_gate)
                {
                    completed = true;
                    if (running is not null)
                    {
                        _ = _tasks.Remove(running);
                    }
                }
            }
        });

        lock (_gate)
        {
            if (!completed && !_closed)
            {
                _ = _tasks.Add(running);
            }
        }
    }

    internal async ValueTask CloseAllAndDrainAsync()
    {
        TcpClient[] sockets;
        Task[] tasks;
        lock (_gate)
        {
            _closed = true;
            sockets = [.. _sockets.Values];
            _sockets.Clear();
            tasks = [.. _tasks];
        }

        foreach (var socket in sockets)
        {
            DisposeQuietly(socket);
        }

        try
        {
            await Task.WhenAll(tasks).ConfigureAwait(false);
        }
        catch (Exception ex) when (IsShutdownException(ex))
        {
            _ = ex;
        }
    }

    private static bool IsShutdownException(Exception ex) =>
        ex is OperationCanceledException or IOException or SocketException or ObjectDisposedException or AggregateException;

    private static void DisposeQuietly(TcpClient client)
    {
        try
        {
            client.Close();
            client.Dispose();
        }
        catch (Exception ex) when (IsShutdownException(ex))
        {
            _ = ex;
        }
    }
}
