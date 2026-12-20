using Aw.RemoteLink.Core;

namespace Aw.RemoteLink.Infrastructure.OpenSsh;

/// <summary>Reads what the ssh program writes on standard error. With LogLevel DEBUG1 it names the host key; those lines start with 'debug1:' and are no reason for anything.</summary>
internal static class SshTalk
{
    private static readonly string[] _noise = ["debug1:", "Transferred: sent ", "Bytes per second: sent "];
    private static readonly string[] _shown = ["debug1: Server host key: ", "debug1: Server host certificate: "];

    // In this order: a refused host key also ends in other lines, and a jump host can add its own.
    private static readonly (string Says, SshOpenFailureKind Kind)[] _reasons =
    [
        ("Host key verification failed", SshOpenFailureKind.KnownHostsRefused),
        ("REMOTE HOST IDENTIFICATION HAS CHANGED", SshOpenFailureKind.KnownHostsRefused),
        ("Permission denied (", SshOpenFailureKind.KeyRejected),
        ("Too many authentication failures", SshOpenFailureKind.KeyRejected),
        ("Could not resolve hostname", SshOpenFailureKind.NameNotFound),
        ("Connection refused", SshOpenFailureKind.Refused),
        ("timed out", SshOpenFailureKind.TimedOut),
        ("No route to host", SshOpenFailureKind.Unreachable),
        ("Network is unreachable", SshOpenFailureKind.Unreachable),
    ];

    /// <summary>The host key in a line, or null when the line shows none.</summary>
    internal static HostKeyOffer? HostKey(string line)
    {
        const string Hash = "SHA256:";
        var start = _shown.FirstOrDefault(s => line.StartsWith(s, StringComparison.Ordinal));
        var words = start is null ? [] : line[start.Length..].Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return words.Length >= 2 && words[1].StartsWith(Hash, StringComparison.Ordinal)
            ? new HostKeyOffer(words[0], words[1][Hash.Length..].TrimEnd(',').TrimEnd('='), Bits(words[0]))
            : null;
    }

    /// <summary>Whether the line says nothing about why a connection ended: a debug line, or the traffic count that ssh prints last at this log level.</summary>
    internal static bool IsNoise(string line) => _noise.Any(n => line.StartsWith(n, StringComparison.Ordinal));

    /// <summary>Whether the line says that the ssh server forbids a forward. A port where nothing listens reads 'connect failed' instead.</summary>
    internal static bool ForbidsForward(string line) => line.Contains("open failed: administratively prohibited", StringComparison.Ordinal);

    /// <summary>Why a connect failed.</summary>
    /// <param name="said">The lines that are no debug lines.</param>
    /// <param name="host">The host, for the fix.</param>
    /// <param name="offered">The host key the computer showed, or null.</param>
    internal static SshOpenFailure Failure(IReadOnlyList<string> said, string host, HostKeyOffer? offered)
    {
        var last = LinkRules.Clean(said.LastOrDefault(static l => !string.IsNullOrWhiteSpace(l)) ?? "ssh gave no reason");
        foreach (var (says, kind) in _reasons)
        {
            if (said.Any(l => l.Contains(says, StringComparison.OrdinalIgnoreCase)))
            {
                return kind == SshOpenFailureKind.KnownHostsRefused
                    ? new SshOpenFailure(kind, $"ssh doesn't trust the host key of {host}. Run 'ssh {host}' in a terminal and answer ssh there. ssh said: {last}", offered)
                    : new SshOpenFailure(kind, last);
            }
        }

        return new SshOpenFailure(SshOpenFailureKind.Other, last);
    }

    // ssh prints no size here. The name gives it for every type but RSA, where 0 says unknown.
    private static int Bits(string type) => type switch
    {
        _ when type.Contains("ed25519", StringComparison.Ordinal) || type.Contains("nistp256", StringComparison.Ordinal) => 256,
        _ when type.Contains("nistp384", StringComparison.Ordinal) => 384,
        _ when type.Contains("nistp521", StringComparison.Ordinal) => 521,
        _ => 0,
    };
}
