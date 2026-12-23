using System.Security.Cryptography;
using System.Text;

namespace Aw.Sindri.Infrastructure.Launch;

/// <summary>
/// What tells one Sindri home's names from another's on the same computer (issues 5792 and 5954): the tmux server and the Mate's Rex session
/// are shared by every Sindri of the user, so a home that is not the default one adds a short hash of its path to both names.
/// The default home adds nothing, so the sessions that ran before this rule keep their names.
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
    /// <returns>Its 'sindri-app' folder.</returns>
    internal static string DefaultIn(string stateDirectory) => Path.Combine(stateDirectory, "sindri-app");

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
