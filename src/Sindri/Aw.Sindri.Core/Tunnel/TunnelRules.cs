using System.Text;
using Aw.Kernel;

namespace Aw.Sindri.Core.Tunnel;

/// <summary>The keeper's pure decisions: which failure it tries again after, how long it waits, and what ssh's stderr means.</summary>
public static class TunnelRules
{
    /// <summary>How often a connected tunnel is probed.</summary>
    public static readonly TimeSpan ProbeEvery = TimeSpan.FromSeconds(15);

    /// <summary>How long a new tunnel has to answer its first probe.</summary>
    public static readonly TimeSpan ReadyWithin = TimeSpan.FromSeconds(20);

    /// <summary>The cap of one ssh command on the host.</summary>
    public static readonly TimeSpan CommandWithin = TimeSpan.FromSeconds(30);

    /// <summary>Failed probes in a row that make a connected tunnel a dropped one (a laptop that slept keeps a dead ssh for a while).</summary>
    public const int ProbeFailures = 2;

    private const int CleanLimit = 300;

    private static readonly string[] _hostKey = ["Host key verification failed", "REMOTE HOST IDENTIFICATION HAS CHANGED", "No matching host key"];
    private static readonly string[] _login = ["Permission denied", "Too many authentication failures"];
    private static readonly string[] _forward = ["remote port forwarding failed", "Could not request local forwarding", "cannot listen to port", "Address already in use"];

    private static readonly TimeSpan _longest = TimeSpan.FromSeconds(15);

    /// <summary>The wait before a reconnect try: 1 s, doubling, capped at 15 s.</summary>
    /// <param name="attempt">The try, from 1.</param>
    /// <returns>The wait.</returns>
    public static TimeSpan Backoff(int attempt)
    {
        var seconds = attempt <= 1 ? 1 : attempt >= 5 ? 15 : 1 << (attempt - 1);
        return TimeSpan.FromSeconds(seconds) < _longest ? TimeSpan.FromSeconds(seconds) : _longest;
    }

    /// <summary>
    /// Whether the keeper tries again by itself. Before the first connect it never does: the person is at the keyboard and reads the reason. After it, a host
    /// it can't reach, a stopped Sindri and a lost tunnel pass (sleep, a network change, a restart); everything else needs the person.
    /// </summary>
    /// <param name="failure">What went wrong.</param>
    /// <param name="everConnected">True once this keeper had a working tunnel.</param>
    /// <returns>True to reconnect after a wait.</returns>
    public static bool Retries(Error failure, bool everConnected)
    {
        ArgumentNullException.ThrowIfNull(failure);
        return everConnected
            && (failure.Code == SindriErrors.SshUnreachable.Code || failure.Code == SindriErrors.RemoteSindriStopped.Code || failure.Code == SindriErrors.TunnelFailed.Code);
    }

    /// <summary>Turns a failed ssh's stderr into the error the person reads. ssh's own last line is kept in it.</summary>
    /// <param name="host">The host.</param>
    /// <param name="stderr">What ssh wrote.</param>
    /// <returns>The error.</returns>
    public static Error SshFailure(SshHost host, string stderr)
    {
        ArgumentNullException.ThrowIfNull(host);
        ArgumentNullException.ThrowIfNull(stderr);
        var said = Clean(LastLine(stderr));
        if (HasAny(stderr, _hostKey))
        {
            return SindriErrors.SshHostKey.With($"ssh doesn't trust {host}'s key: {said} (fix: run 'ssh {host}' once in a terminal and answer ssh there; Sindri never answers it)");
        }

        if (HasAny(stderr, _login))
        {
            return SindriErrors.SshLogin.With($"ssh couldn't log in to {host}: {said} (fix: load your key into the ssh agent, 'ssh-add'; a password or a 2FA prompt needs the pasted 'ssh -L' command)");
        }

        return HasAny(stderr, _forward)
            ? SindriErrors.ForwardConflict.With($"ssh couldn't open the forward to {host}: {said} (fix: your ssh config has a LocalForward, RemoteForward or DynamicForward for {host} whose port is taken, likely by your own open ssh session; close that session, or move those lines to another Host entry)")
            : SindriErrors.SshUnreachable.With($"ssh couldn't reach {host}: {said} (fix: check 'ssh {host}' in a terminal)");
    }

    /// <summary>
    /// Makes text from ssh or from a host safe to print: drops every control character (C0 and C1, so no terminal escape survives), turns each run of
    /// whitespace into one space, and cuts to 300 characters with an ellipsis.
    /// </summary>
    /// <param name="text">What ssh or the host wrote.</param>
    /// <returns>The clean text.</returns>
    public static string Clean(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var clean = new StringBuilder(Math.Min(text.Length, CleanLimit + 1));
        var gap = false;
        foreach (var c in text)
        {
            if (char.IsWhiteSpace(c))
            {
                gap = clean.Length > 0;
            }
            else if (!char.IsControl(c))
            {
                _ = gap ? clean.Append(' ').Append(c) : clean.Append(c);
                gap = false;
            }
        }

        return clean.Length > CleanLimit ? clean.ToString(0, CleanLimit).TrimEnd() + "…" : clean.ToString();
    }

    private static bool HasAny(string text, string[] parts) => parts.Any(part => Has(text, part));

    private static bool Has(string text, string part) => text.Contains(part, StringComparison.OrdinalIgnoreCase);

    private static string LastLine(string text)
    {
        var lines = text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return lines.Length == 0 ? "ssh gave no reason" : lines[^1];
    }
}
