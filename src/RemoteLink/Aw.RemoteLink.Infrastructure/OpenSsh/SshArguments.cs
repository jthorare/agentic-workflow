using System.Globalization;
using Aw.RemoteLink.Core;

namespace Aw.RemoteLink.Infrastructure.OpenSsh;

/// <summary>
/// The command lines of the ssh program, each a list of arguments and never a shell string. One long-running ssh holds the connection (the master). Every command and
/// every forward is a short ssh that talks to it through the control socket.
/// </summary>
internal static class SshArguments
{
    // The master runs this and reads its input from a pipe this process holds. When this process ends, however it ends, the pipe closes, the command ends and ssh with it.
    private const string UntilThePipeCloses = "cat >/dev/null";

    // Nobody is there to answer a prompt, so a prompt is a failure. The host key check stays on, whatever the config says: an unknown or changed key ends the connect.
    // Nothing of the person's config opens another port, runs a command or lends the computer their agent.
    private static readonly string[] _master =
    [
        "-o", "BatchMode=yes", "-o", "StrictHostKeyChecking=yes", "-o", "ConnectTimeout=10", "-o", "ServerAliveInterval=15", "-o", "ServerAliveCountMax=3",
        "-o", "ControlMaster=yes", "-o", "ControlPersist=no", "-o", "ClearAllForwardings=yes", "-o", "PermitLocalCommand=no", "-o", "RemoteCommand=none",
        "-o", "ForwardAgent=no", "-o", "ForwardX11=no", "-o", "Tunnel=no", "-o", "LogLevel=INFO", "-T",

        // Nothing of the config may send ssh to the background or change what runs. And a key that DNS vouches for would skip the command that hands it over.
        "-o", "ForkAfterAuthentication=no", "-o", "StdinNull=no", "-o", "SessionType=default", "-o", "VerifyHostKeyDNS=no",

        // %f is written the way the config says, and only SHA256 is read back.
        "-o", "FingerprintHash=sha256",
    ];

    // With no config file, so no LocalForward line of the person rides along. The failing proxy matters: without a master, ssh would sign in on a connection of its own.
    private static readonly string[] _client = ["-F", "none", "-o", "BatchMode=yes", "-o", "ControlMaster=no", "-o", "ProxyCommand=false"];

    /// <summary>Whether ssh can only read this as a destination: a name that starts with '-' is an option to it.</summary>
    internal static bool Takes(SshEndpoint endpoint) =>
        Plain(endpoint.Host) && Plain(endpoint.User) && !endpoint.Host.Contains('@', StringComparison.Ordinal) && endpoint.Port is > 0 and <= 65535;

    // ssh runs this itself, without a shell, and fills %I, %t and %f from the key exchange: nothing the server sends as text reaches it. It prints nothing, so it
    // adds no key of its own to the known ones.
    private const string HandOver = "KnownHostsCommand=/bin/sh -c 'if [ \"$1\" = HOSTNAME ]; then echo \"$2 $3\" > \"$4\"; fi' aw %I %t %f ";

    /// <summary>Whether the path of the file for the host key can stand in the command.</summary>
    internal static bool Quotable(string path) => !path.Contains('"', StringComparison.Ordinal) && !path.Contains('\\', StringComparison.Ordinal);

    internal static IReadOnlyList<string> Master(SshEndpoint endpoint, string? config, string socket, string hostKey) =>
    [
        .. config is null ? (string[])[] : ["-F", config], .. _master, "-o", Control(socket), "-o", HandOver + "\"" + Percent(hostKey) + "\"",
        "-p", endpoint.Port.ToString(CultureInfo.InvariantCulture), "-l", endpoint.User, "--", endpoint.Host, UntilThePipeCloses,
    ];

    internal static IReadOnlyList<string> Command(string socket, string command) => [.. _client, "-o", Control(socket), "-n", "-T", "--", "master", command];

    internal static IReadOnlyList<string> Open(string socket, int local, int remote) => Ask(socket, "forward", ["-L", Pair(local, remote)]);

    internal static IReadOnlyList<string> Cancel(string socket, int local, int remote) => Ask(socket, "cancel", ["-L", Pair(local, remote)]);

    internal static IReadOnlyList<string> Exit(string socket) => Ask(socket, "exit", []);

    private static IReadOnlyList<string> Ask(string socket, string what, string[] more) => [.. _client, "-o", Control(socket), "-O", what, .. more, "--", "master"];

    private static string Pair(int local, int remote) => string.Create(CultureInfo.InvariantCulture, $"127.0.0.1:{local}:127.0.0.1:{remote}");

    // ssh expands '%' in a control path and in a command.
    private static string Control(string socket) => "ControlPath=" + Percent(socket);

    private static string Percent(string path) => path.Replace("%", "%%", StringComparison.Ordinal);

    private static bool Plain(string text) => text is { Length: > 0 and <= 253 } && text[0] != '-' && !text.Any(static c => char.IsWhiteSpace(c) || char.IsControl(c));
}
