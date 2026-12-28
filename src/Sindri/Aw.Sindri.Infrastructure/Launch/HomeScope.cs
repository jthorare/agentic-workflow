using System.Security.Cryptography;
using System.Text;

namespace Aw.Sindri.Infrastructure.Launch;

/// <summary>
/// What tells one Sindri home's names from another's on the same computer (issues 5792 and 5954): the tmux server and the Mate's Rex session
/// are shared by every Sindri of the user, so a home that is not the default one adds a short hash of its path to both names.
/// The default home adds nothing, so the sessions that ran before this rule keep their names. A scratch Sindri whose HOME or AW_STATE_DIR was moved has a
/// default home of its own, and the plain names belong to the installed Sindri: with one in the account's own home folder, only that one has them (issue 7062).
/// </summary>
internal static class HomeScope
{
    /// <summary>The home a Sindri has when no variable names one: <c lang="text">~/.agentic-workflow/sindri-app</c>.</summary>
    internal static string DefaultHome { get; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".agentic-workflow", "sindri-app");

    /// <summary>What a name of <paramref name="home"/> ends with.</summary>
    /// <param name="home">The Sindri home.</param>
    /// <returns>Nothing for the default home, else '-' and 8 hex digits.</returns>
    internal static string Suffix(string home) => Suffix(home, DefaultHome);

    /// <summary>The default home of a box whose state directory is <paramref name="stateDirectory"/> (AW_STATE_DIR, else ~/.agentic-workflow).</summary>
    /// <param name="stateDirectory">The state directory.</param>
    /// <returns>The home that has the plain names.</returns>
    internal static string DefaultIn(string stateDirectory) => DefaultIn(stateDirectory, AccountHome.Read());

    /// <summary>The same for an account whose home folder is <paramref name="accountHome"/>: the installed Sindri's home when there is one, else the state directory's.</summary>
    /// <param name="stateDirectory">The state directory.</param>
    /// <param name="accountHome">The account's own home folder, whatever HOME says, or null when it can't be read.</param>
    /// <returns>The home that has the plain names.</returns>
    internal static string DefaultIn(string stateDirectory, string? accountHome)
    {
        var own = Path.Combine(stateDirectory, "sindri-app");
        if (accountHome is null)
        {
            return own;
        }

        var installed = Path.Combine(accountHome, ".agentic-workflow", "sindri-app");
        return Directory.Exists(installed) && !string.Equals(RealPath.Normal(installed), RealPath.Normal(own), StringComparison.Ordinal) ? installed : own;
    }

    /// <summary>What a name of <paramref name="home"/> ends with, given which home is the default one.</summary>
    /// <param name="home">The Sindri home.</param>
    /// <param name="defaultHome">The default home.</param>
    /// <returns>Nothing for the default home, else '-' and 8 hex digits.</returns>
    internal static string Suffix(string home, string defaultHome)
    {
        var full = Normal(home);
        return string.Equals(full, Normal(defaultHome), StringComparison.Ordinal)
            ? string.Empty
            : "-" + Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(full)))[..8];
    }

    private static string Normal(string path) => Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
}
