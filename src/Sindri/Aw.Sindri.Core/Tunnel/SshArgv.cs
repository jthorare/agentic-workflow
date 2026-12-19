using System.Globalization;

namespace Aw.Sindri.Core.Tunnel;

/// <summary>
/// The three ssh command lines Sindri runs (tunnel design 2). Each is an argv array, with '--' before the host. ssh does the host-key check itself: nothing here
/// answers it or turns it off, and BatchMode makes a prompt a failure instead of a hang.
/// </summary>
public static class SshArgv
{
    /// <summary>The remote command that reads the host's remote-access state. One fixed string: no input of the person is in it.</summary>
    public const string StatusCommand = "PATH=\"$HOME/.local/bin:$PATH\" sindri remote status --json";

    /// <summary>The remote command that mints a pair code. One fixed string.</summary>
    public const string PairCommand = "PATH=\"$HOME/.local/bin:$PATH\" sindri remote pair --json";

    private static readonly string[] _options =
    [
        "-o", "BatchMode=yes", "-o", "ConnectTimeout=10", "-o", "ServerAliveInterval=15", "-o", "ServerAliveCountMax=3",
    ];

    // Never forward an agent or X11, never run a LocalCommand from the person's config.
    private static readonly string[] _safe = ["-o", "PermitLocalCommand=no", "-o", "ForwardAgent=no", "-o", "ForwardX11=no"];

    // For the short runs (-G and a remote command): a RemoteCommand in the config would make ssh refuse a command line, and the person's own LocalForward
    // lines must not break a status read. The tunnel can't take ClearAllForwardings: it clears the -L that is the tunnel.
    private static readonly string[] _short = ["-o", "RemoteCommand=none", "-o", "ClearAllForwardings=yes"];

    /// <summary>'ssh -G': what ssh resolves the host to, with no connection.</summary>
    /// <param name="host">The host.</param>
    /// <param name="config">An ssh config file to read instead of the person's own, or null.</param>
    /// <returns>The arguments.</returns>
    public static IReadOnlyList<string> Resolve(SshHost host, string? config)
    {
        ArgumentNullException.ThrowIfNull(host);
        return [.. Config(config), .. _options, .. _safe, .. _short, "-G", "--", host.Value];
    }

    /// <summary>One command on the host, its output on stdout, no terminal.</summary>
    /// <param name="host">The host.</param>
    /// <param name="config">An ssh config file to read instead of the person's own, or null.</param>
    /// <param name="command">The remote command, one of this class's constants.</param>
    /// <returns>The arguments.</returns>
    public static IReadOnlyList<string> Command(SshHost host, string? config, string command)
    {
        ArgumentNullException.ThrowIfNull(host);
        return [.. Config(config), .. _options, .. _safe, .. _short, "-o", "RequestTTY=no", "-o", "ControlMaster=no", "-o", "ControlPath=none", "-n", "--", host.Value, command];
    }

    /// <summary>The port forward: no remote command, no shared connection, both ends on loopback, and ssh exits when the forward can't be made.</summary>
    /// <param name="host">The host.</param>
    /// <param name="config">An ssh config file to read instead of the person's own, or null.</param>
    /// <param name="ports">The local port ssh listens on and the host's RemotePort it reaches.</param>
    /// <returns>The arguments.</returns>
    public static IReadOnlyList<string> Tunnel(SshHost host, string? config, TunnelPorts ports)
    {
        ArgumentNullException.ThrowIfNull(host);
        ArgumentNullException.ThrowIfNull(ports);
        var forward = string.Create(CultureInfo.InvariantCulture, $"127.0.0.1:{ports.Local}:127.0.0.1:{ports.Remote}");
        return
        [
            .. Config(config), .. _options, .. _safe, "-o", "RemoteCommand=none", "-o", "RequestTTY=no", "-o", "ExitOnForwardFailure=yes", "-o", "ControlMaster=no", "-o", "ControlPath=none",
            "-n", "-N", "-L", forward, "--", host.Value,
        ];
    }

    private static string[] Config(string? config) => config is { Length: > 0 } ? ["-F", config] : [];
}
