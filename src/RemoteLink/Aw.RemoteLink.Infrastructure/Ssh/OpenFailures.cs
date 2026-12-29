using System.Net.Sockets;
using Aw.RemoteLink.Core;
using Renci.SshNet.Common;

namespace Aw.RemoteLink.Infrastructure.Ssh;

/// <summary>Turns what SSH.NET threw while it connected into a reason the link knows.</summary>
internal static class OpenFailures
{
    internal static SshOpenFailure From(Exception thrown, HostKeyGate gate, SignInMethods methods) => (gate.Refused, thrown) switch
    {
        ({ } offered, _) => new SshOpenFailure(SshOpenFailureKind.HostKeyRejected, "the host key is not trusted", offered),
        (_, SshAuthenticationException) => new SshOpenFailure(methods.Refused, thrown.Message),
        (_, SshOperationTimeoutException) => new SshOpenFailure(SshOpenFailureKind.TimedOut, thrown.Message),
        (_, SocketException socket) => new SshOpenFailure(OfSocket(socket.SocketErrorCode), thrown.Message),

        // why: a server with a low MaxAuthTries says goodbye instead of refusing the key, and trying again can't change that (OpenSsh/SshTalk does the same)
        (_, SshConnectionException) when thrown.Message.Contains("Too many authentication failures", StringComparison.OrdinalIgnoreCase) => new SshOpenFailure(methods.Refused, thrown.Message),
        _ => new SshOpenFailure(SshOpenFailureKind.Other, thrown.Message),
    };

#pragma warning disable IDE0072 // why: the enum has 47 socket errors, and every other one means "something else"
    private static SshOpenFailureKind OfSocket(SocketError error) => error switch
    {
        SocketError.ConnectionRefused => SshOpenFailureKind.Refused,
        SocketError.TimedOut => SshOpenFailureKind.TimedOut,
        SocketError.HostNotFound or SocketError.NoData or SocketError.TryAgain or SocketError.NoRecovery => SshOpenFailureKind.NameNotFound,
        SocketError.NetworkUnreachable or SocketError.HostUnreachable or SocketError.NetworkDown or SocketError.HostDown => SshOpenFailureKind.Unreachable,
        _ => SshOpenFailureKind.Other,
    };
#pragma warning restore IDE0072
}
