using System.Globalization;
using System.Net;
using System.Net.Sockets;
using Aw.Kernel;
using Aw.RemoteLink.Core;
using Renci.SshNet;

namespace Aw.RemoteLink.Infrastructure.Ssh;

/// <summary>
/// One SSH.NET connection. The drop comes from the library's error event. A server that says goodbye first raises no such event, so a look at 'IsConnected' each second
/// finds that case; after any other drop 'IsConnected' can stay true. From the drop on no call goes into the library again: running calls end, new ones are refused, and
/// the client is closed aside without a wait.
/// </summary>
internal sealed class SshNetSession : ISshSession
{
    private const string Lost = "connection lost";
    private const string WhereSshListens = "echo \"$SSH_CONNECTION\"";
    private const int ConnectionWords = 4;
    private readonly SshClient _client;
    private readonly SignInMethods _methods;
    private readonly TimeProvider _clock;
#pragma warning disable CA2213 // why: it has no timer, so it holds nothing to release, and a running call may still read its token
    private readonly CancellationTokenSource _gone = new();
#pragma warning restore CA2213
    private readonly TaskCompletionSource<string> _dropped = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly ITimer _look;
    private int _closed;

    internal SshNetSession(SshClient client, SignInMethods methods, TimeProvider clock)
    {
        (_client, _methods, _clock) = (client, methods, clock);
        client.ErrorOccurred += (_, e) => Drop(e.Exception.Message);
        _look = clock.CreateTimer(_ => Look(), state: null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
    }

    internal bool IsDropped => _dropped.Task.IsCompleted;

    public Task<string> Dropped(CancellationToken cancellationToken) => _dropped.Task.WaitAsync(cancellationToken);

    public async ValueTask<SshRun> Run(string command, TimeSpan limit, CancellationToken cancellationToken)
    {
        if (IsDropped)
        {
            return Unfinished(Lost);
        }

        using var late = new CancellationTokenSource(limit, _clock);
        using var ends = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, late.Token, _gone.Token);
        try
        {
            return await Task.Run(() => Execute(command, ends.Token), ends.Token).WaitAsync(ends.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return Unfinished(IsDropped ? Lost : "no answer in time");
        }
        catch (Exception thrown)
        {
            return Unfinished(thrown.Message);
        }
    }

    public async ValueTask<Result<ISshForward>> Forward(int remotePort, CancellationToken cancellationToken)
    {
        if (IsDropped)
        {
            return RemoteLinkErrors.ForwardFailed.With(Lost);
        }

        using var ends = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _gone.Token);
        if (remotePort is < 1 or > IPEndPoint.MaxPort)
        {
            return RemoteLinkErrors.ForwardFailed.With("the computer named a port that doesn't exist");
        }

        var forward = Forwarding(SshNetForward.Loopback, remotePort);
        try
        {
            await Task.Run(forward.Start, ends.Token).WaitAsync(ends.Token).ConfigureAwait(false);
            if (!await RefusesForwards(forward, ends.Token).ConfigureAwait(false))
            {
                return forward;
            }

            await forward.DisposeAsync().ConfigureAwait(false);
            return RemoteLinkErrors.ForwardRefused.With("the ssh server on the computer refused the port forward, or nothing listens on Sindri's port yet");
        }
        catch (Exception thrown)
        {
            await forward.DisposeAsync().ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            return RemoteLinkErrors.ForwardFailed.With(LinkRules.Clean(IsDropped ? Lost : thrown.Message));
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _closed, 1) != 0)
        {
            return;
        }

        if (IsDropped)
        {
            _ = Aside.Start(Close);
            return;
        }

        await Aside.Within(Close, SshNetLimits.Close, _clock).ConfigureAwait(false);
    }

    /// <summary>Starts the look for a goodbye. Only a client that signed in: before that it counts as not connected.</summary>
    internal void Watch() => _look.Change(SshNetLimits.Look, SshNetLimits.Look);

    /// <summary>Closes without a wait: the connect failed or nobody wants it any more.</summary>
    internal void Abandon()
    {
        if (Interlocked.Exchange(ref _closed, 1) == 0)
        {
            _ = Aside.Start(Close);
        }
    }

    private static SshRun Unfinished(string why) => new(-1, string.Empty, why, TimedOut: true);

    private SshNetForward Forwarding(string host, int port) => new(_client, host, port, () => IsDropped, _clock);

    // The library doesn't say why a forwarded connection failed: it closes the local side, for a server that forbids forwards as for a port where nothing listens.
    // So a connection that closes is tried again with the port of the ssh server itself, which surely listens. When that one gives no greeting either, the server
    // forbids forwards, or it allows only Sindri's port (PermitOpen) and nothing listens there yet. So the answer names both, and a reconnect tries it a few times. The command in between makes sure the computer has dealt with the first connection: it reads both in order.
    private async ValueTask<bool> RefusesForwards(SshNetForward forward, CancellationToken cancellationToken)
    {
        using var probe = new TcpClient(AddressFamily.InterNetwork);
        await probe.ConnectAsync(IPAddress.Loopback, forward.LocalPort, cancellationToken).ConfigureAwait(false);
        await forward.Asked.WaitAsync(SshNetLimits.ForwardCheck, _clock, cancellationToken).ConfigureAwait(false);
        var where = await Run(WhereSshListens, SshNetLimits.ForwardCheck, cancellationToken).ConfigureAwait(false);
        if (await Ends(probe, SshNetLimits.ForwardClose, cancellationToken).ConfigureAwait(false) != Ending.Closed)
        {
            return false;
        }

        var words = where.Stdout.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        return words.Length == ConnectionWords && int.TryParse(words[^1], NumberStyles.None, CultureInfo.InvariantCulture, out var port)
            && await ClosesUnread(words[^2], port, cancellationToken).ConfigureAwait(false);
    }

    private async ValueTask<bool> ClosesUnread(string host, int port, CancellationToken cancellationToken)
    {
        var greeted = Forwarding(host, port);
        await using (greeted.ConfigureAwait(false))
        {
            greeted.Start();
            using var caller = new TcpClient(AddressFamily.InterNetwork);
            await caller.ConnectAsync(IPAddress.Loopback, greeted.LocalPort, cancellationToken).ConfigureAwait(false);
            return await Ends(caller, SshNetLimits.ForwardCheck, cancellationToken).ConfigureAwait(false) == Ending.Closed;
        }
    }

    // What the first read of a connection gives within the limit.
    private async ValueTask<Ending> Ends(TcpClient connection, TimeSpan limit, CancellationToken cancellationToken)
    {
        using var late = new CancellationTokenSource(limit, _clock);
        using var ends = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, late.Token);
        try
        {
            return await connection.GetStream().ReadAsync(new byte[1], ends.Token).ConfigureAwait(false) == 0 ? Ending.Closed : Ending.Spoke;
        }
        catch (IOException)
        {
            return Ending.Closed;
        }
        catch (OperationCanceledException)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return Ending.Open;
        }
    }

    private async Task<SshRun> Execute(string command, CancellationToken cancellationToken)
    {
        var running = _client.CreateCommand(command);
        try
        {
            await running.ExecuteAsync(cancellationToken).ConfigureAwait(false);
            return new SshRun(running.ExitStatus ?? -1, running.Result, running.Error);
        }
        finally
        {
            _ = Aside.Start(running.Dispose);
        }
    }

    private void Look()
    {
        try
        {
            if (Volatile.Read(ref _closed) == 0 && !_client.IsConnected)
            {
                Drop("the computer ended the connection");
            }
        }
        catch (ObjectDisposedException)
        {
            // Closed between the two reads.
        }
    }

    private void Drop(string why)
    {
        if (_dropped.TrySetResult(LinkRules.Clean(why)))
        {
            _ = _gone.CancelAsync();
        }
    }

    private void Close()
    {
        _look.Dispose();
        _client.Dispose();
        _methods.Dispose();
    }
}
