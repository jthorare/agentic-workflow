using System.Net.Sockets;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using Aw.Sindri.Core.Control;
using Aw.Sindri.Core.Profile;

namespace Aw.Sindri.Host.Executor;

/// <summary>
/// Broker protocol v1 (docs/csharp/executor.md) on an owner-only Unix socket. 'OPEN 1 &lt;base64 directory&gt;' binds the connection
/// to the profile repo that directory belongs to, and is answered 'CA &lt;base64 DER&gt;' or 'DENIED'. Each 'AUTHORIZE' rechecks the
/// binding and is answered 'BEARER &lt;value&gt;' or 'DENIED'. The session ends with the connection.
/// </summary>
internal sealed class ExecutorBroker(X509Certificate2 authority, ExecutorSessions sessions, IRepoLocator locator, IApprovedProfile profile)
{
    private const string Open = "OPEN 1 ";

    internal async Task Accept(Socket listener, CancellationToken cancellationToken)
    {
        try
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                var connection = await listener.AcceptAsync(cancellationToken).ConfigureAwait(false);
                _ = Serve(connection, cancellationToken);
            }
        }
        catch (Exception e) when (e is OperationCanceledException or ObjectDisposedException or SocketException)
        {
            // serve is stopping
        }
    }

    private async Task Serve(Socket connection, CancellationToken cancellationToken)
    {
        ExecutorSession? session = null;
        try
        {
            using (connection)
            {
                await using var stream = new NetworkStream(connection);
                using var reader = new StreamReader(stream, Encoding.ASCII, detectEncodingFromByteOrderMarks: false, leaveOpen: true);
                var first = await reader.ReadLineAsync(cancellationToken).ConfigureAwait(false);
                if (first is null || !first.StartsWith(Open, StringComparison.Ordinal))
                {
                    return;
                }

                var directory = Encoding.UTF8.GetString(Convert.FromBase64String(first[Open.Length..]));
                if (await Repo(directory, cancellationToken).ConfigureAwait(false) is not { } repo)
                {
                    await Write(stream, "DENIED", cancellationToken).ConfigureAwait(false);
                    return;
                }

                session = new ExecutorSession(directory, repo);
                await Write(stream, "CA " + Convert.ToBase64String(authority.RawData), cancellationToken).ConfigureAwait(false);
                await Grants(reader, stream, session, cancellationToken).ConfigureAwait(false);
            }
        }
        catch (Exception e) when (e is IOException or SocketException or OperationCanceledException or FormatException or ArgumentException)
        {
            // the worker went away or sent something that is not the protocol: the session ends
        }
        finally
        {
            if (session is not null)
            {
                sessions.Close(session);
            }
        }
    }

    // every AUTHORIZE rechecks that the directory still belongs to the session's repo
    private async Task Grants(StreamReader reader, NetworkStream stream, ExecutorSession session, CancellationToken cancellationToken)
    {
        while (await reader.ReadLineAsync(cancellationToken).ConfigureAwait(false) is { } line)
        {
            var granted = string.Equals(line, "AUTHORIZE", StringComparison.Ordinal)
                && string.Equals(await Repo(session.Directory, cancellationToken).ConfigureAwait(false), session.Repo, StringComparison.Ordinal);
            await Write(stream, granted ? "BEARER " + sessions.Authorize(session) : "DENIED", cancellationToken).ConfigureAwait(false);
        }
    }

    private async ValueTask<string?> Repo(string directory, CancellationToken cancellationToken)
    {
        if (!Path.IsPathFullyQualified(directory))
        {
            return null;
        }

        var latest = await profile.Latest(cancellationToken).ConfigureAwait(false);
        return latest is { IsSuccess: true, Value: { } loaded }
            ? (await locator.Locate(directory, loaded.Profile.Repos ?? [], cancellationToken).ConfigureAwait(false))?.Value
            : null;
    }

    private static ValueTask Write(NetworkStream stream, string line, CancellationToken cancellationToken) =>
        stream.WriteAsync(Encoding.ASCII.GetBytes(line + "\n"), cancellationToken);
}
