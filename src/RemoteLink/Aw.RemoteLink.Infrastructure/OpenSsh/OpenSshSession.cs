using System.Net;
using System.Net.Sockets;
using Aw.Kernel;
using Aw.RemoteLink.Core;
using Aw.RemoteLink.Infrastructure.Ssh;

namespace Aw.RemoteLink.Infrastructure.OpenSsh;

/// <summary>One connection of the ssh program. It is gone when that ssh ends, and from then on no call can reach the computer: a command never opens a connection of its own.</summary>
internal sealed class OpenSshSession(SshMaster master, TimeProvider clock) : ISshSession
{
    private const string Lost = "connection lost";

    public Task<string> Dropped(CancellationToken cancellationToken) => master.Ended.WaitAsync(cancellationToken);

    public async ValueTask<SshRun> Run(string command, TimeSpan limit, CancellationToken cancellationToken)
    {
        using var late = new CancellationTokenSource(limit, clock);
        try
        {
            var (exit, written, said) = await Ask(SshArguments.Command(master.Socket, command), late.Token, cancellationToken).ConfigureAwait(false);
            return master.Ended.IsCompleted ? Unfinished(Lost) : new SshRun(exit, written, said);
        }
        catch (OperationCanceledException)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return Unfinished(master.Ended.IsCompleted ? Lost : "no answer in time");
        }
    }

    public async ValueTask<Result<ISshForward>> Forward(int remotePort, CancellationToken cancellationToken)
    {
        var said = Lost;
        for (var tries = 0; tries < OpenSshLimits.PortTries && !master.Ended.IsCompleted; tries++)
        {
            var local = FreePort();
            using var late = new CancellationTokenSource(OpenSshLimits.Control, clock);
            try
            {
                var opened = await Ask(SshArguments.Open(master.Socket, local, remotePort), late.Token, cancellationToken).ConfigureAwait(false);
                if (opened.Exit == 0)
                {
#pragma warning disable CA2000 // why: the caller owns the forward, and Checked disposes one that it doesn't hand over
                    return await Checked(new OpenSshForward(this, local, remotePort), cancellationToken).ConfigureAwait(false);
#pragma warning restore CA2000
                }

                said = opened.Error;
            }
            catch (OperationCanceledException)
            {
                cancellationToken.ThrowIfCancellationRequested();
                said = "ssh didn't answer in time";
            }
        }

        return RemoteLinkErrors.ForwardFailed.With(LinkRules.Clean(master.Ended.IsCompleted ? Lost : said));
    }

    public ValueTask DisposeAsync() => master.DisposeAsync();

    /// <summary>Ends a forward. A dead connection has none left.</summary>
    internal async ValueTask Cancel(int local, int remote)
    {
        if (master.Ended.IsCompleted)
        {
            return;
        }

        using var late = new CancellationTokenSource(OpenSshLimits.Control, clock);
        try
        {
            _ = await Ask(SshArguments.Cancel(master.Socket, local, remote), late.Token, CancellationToken.None).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // ssh hangs or is gone; the session's own dispose ends it, and the forward with it.
        }
    }

    private static SshRun Unfinished(string why) => new(-1, string.Empty, why, TimedOut: true);

    private static int FreePort()
    {
        using var free = new TcpListener(IPAddress.Loopback, 0);
        free.Start();
        return ((IPEndPoint)free.LocalEndpoint).Port;
    }

    // One short ssh. It ends with the caller's cancel, at the limit, or when the connection is gone.
    private async Task<(int Exit, string Out, string Error)> Ask(IReadOnlyList<string> arguments, CancellationToken late, CancellationToken cancellationToken)
    {
        using var ends = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, late);
        var asking = SshChild.Run(arguments, ends.Token);
        if (await Task.WhenAny(asking, master.Ended).ConfigureAwait(false) != asking)
        {
            await ends.CancelAsync().ConfigureAwait(false);
        }

        return await asking.ConfigureAwait(false);
    }

    private async ValueTask<Result<ISshForward>> Checked(OpenSshForward forward, CancellationToken cancellationToken)
    {
        var refused = true;
        try
        {
            refused = await Forbidden(forward.LocalPort, cancellationToken).ConfigureAwait(false);
            return refused ? RemoteLinkErrors.ForwardRefused.With("the ssh server on the computer doesn't allow port forwards") : forward;
        }
        catch (Exception thrown) when (thrown is IOException or SocketException)
        {
            return RemoteLinkErrors.ForwardFailed.With(LinkRules.Clean(thrown.Message));
        }
        finally
        {
            if (refused)
            {
                await forward.DisposeAsync().ConfigureAwait(false);
            }
        }
    }

    // ssh opens the local port without asking the computer. The first connection shows whether the server allows it: a forbidden one closes, and ssh says so on standard
    // error. The command in between makes sure the computer has dealt with that connection: it reads both in order.
    private async ValueTask<bool> Forbidden(int port, CancellationToken cancellationToken)
    {
        var before = master.Forbidden;
        using var probe = new TcpClient(AddressFamily.InterNetwork);
        await probe.ConnectAsync(IPAddress.Loopback, port, cancellationToken).ConfigureAwait(false);
        _ = await Run("true", OpenSshLimits.ForwardCheck, cancellationToken).ConfigureAwait(false);
        if (await FirstRead.Of(probe, OpenSshLimits.ForwardClose, clock, cancellationToken).ConfigureAwait(false) != Ending.Closed)
        {
            return false;
        }

        // The line comes through a pipe and can be a moment behind the closed connection.
        for (var waited = TimeSpan.Zero; master.Forbidden == before && waited < OpenSshLimits.ForwardClose; waited += OpenSshLimits.Look)
        {
            await Task.Delay(OpenSshLimits.Look, clock, cancellationToken).ConfigureAwait(false);
        }

        return master.Forbidden != before;
    }
}
