using System.Security.Cryptography;
using System.Text;
using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Infrastructure.Launch;

/// <summary>
/// Which tmux socket a Sindri home's launched sessions live on (issue 5792). tmux sockets are per user, not per home, so only
/// the account's default home keeps the plain name; every other home gets a name of its own.
/// </summary>
internal static class LaunchSocket
{
    /// <summary>The socket name that belongs to a home.</summary>
    /// <param name="home">Sindri's home.</param>
    /// <param name="accountHome">The account's home folder, or null when it can't be read.</param>
    /// <returns>The name.</returns>
    internal static string Name(string home, string? accountHome)
    {
        var real = RealPath.Normal(home);
        return accountHome is not null && string.Equals(real, RealPath.Normal(Path.Combine(accountHome, ".agentic-workflow", "sindri-app")), StringComparison.Ordinal)
            ? TmuxHostOptions.DefaultSocket
            : TmuxHostOptions.DefaultSocket + "-" + Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(real)), 0, 4);
    }

    /// <summary>The socket this serve uses: the old shared one while it still holds an open launch of this home.</summary>
    /// <param name="own">The home's own socket name.</param>
    /// <param name="oldSessions">Lists the sessions on the old shared socket.</param>
    /// <param name="isOpen">Whether a launch is open in this home.</param>
    /// <returns>The name.</returns>
    internal static string Choose(string own, Func<IReadOnlyList<string>> oldSessions, Func<LaunchId, bool> isOpen) =>
        !string.Equals(own, TmuxHostOptions.DefaultSocket, StringComparison.Ordinal)
        && oldSessions().Any(session => session.StartsWith("snd-", StringComparison.Ordinal) && LaunchId.TryFrom(session["snd-".Length..], out var launch) && isOpen(launch))
            ? TmuxHostOptions.DefaultSocket
            : own;
}
