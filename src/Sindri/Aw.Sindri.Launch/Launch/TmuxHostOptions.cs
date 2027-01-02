namespace Aw.Sindri.Infrastructure.Launch;

/// <summary>Where <see cref="TmuxSessionHost"/> finds its tmux (API P10a, U5): the defaults are the product's; a test points them at a private server.</summary>
/// <param name="Executable">The tmux program ('tmux' on the login PATH).</param>
/// <param name="Socket">The server's socket name ('-L'; 'sindri-launch').</param>
/// <param name="TmuxTmpDir">The directory tmux keeps its sockets in (TMUX_TMPDIR), or null for tmux's own default.</param>
internal sealed record TmuxHostOptions(string Executable = "tmux", string Socket = TmuxHostOptions.DefaultSocket, string? TmuxTmpDir = null)
{
    /// <summary>The launcher's own tmux server. Never "sindri": that is the socket of the aw-meta team of the same name, and a launch must not land on it.</summary>
    public const string DefaultSocket = "sindri-launch";

    /// <summary>The options of the Sindri whose home is <paramref name="home"/> (issue 5792): the default home keeps 'sindri-launch', any other home gets a socket of its own.</summary>
    /// <param name="home">The Sindri home.</param>
    /// <returns>The options with that home's socket name.</returns>
    internal static TmuxHostOptions ForHome(string home) => new(Socket: DefaultSocket + HomeScope.Suffix(home));

    /// <summary>The options for a Sindri home on a box with this state directory: its default home keeps <see cref="DefaultSocket"/> also when AW_STATE_DIR moved it.</summary>
    /// <param name="home">The Sindri home.</param>
    /// <param name="stateDirectory">The state directory (AW_STATE_DIR, else ~/.agentic-workflow).</param>
    /// <returns>The options.</returns>
    internal static TmuxHostOptions ForHome(string home, string stateDirectory) => ForHome(home, stateDirectory, AccountHome.Read());

    /// <summary>The same for an account whose home folder is <paramref name="accountHome"/>: a Sindri installed there is the only one with <see cref="DefaultSocket"/> (issue 7062).</summary>
    /// <param name="home">The Sindri home.</param>
    /// <param name="stateDirectory">The state directory.</param>
    /// <param name="accountHome">The account's own home folder, whatever HOME says, or null when it can't be read.</param>
    /// <returns>The options.</returns>
    internal static TmuxHostOptions ForHome(string home, string stateDirectory, string? accountHome) =>
        new(Socket: DefaultSocket + HomeScope.Suffix(home, HomeScope.DefaultIn(stateDirectory, accountHome)));
}
