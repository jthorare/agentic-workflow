using Aw.Sindri.Cli.Delegation;
namespace Aw.Sindri.Cli.Commands;

/// <summary>The one table of where a command line runs. A verb that isn't named here runs here, where <see cref="CommandTable"/> also answers an unknown one.</summary>
internal static class CliRoutes
{
    /// <summary>Where <paramref name="args"/> runs.</summary>
    /// <param name="args">The command line.</param>
    /// <returns>The route.</returns>
    internal static CliRoute Of(string[] args) => args switch
    {
        ["help" or "--help" or "-h"] => CliRoute.Help,
        [] or ["--headless"] or ["serve", ..] => CliRoute.Daemon,
        ["mcp" or "doctor" or "self-heal" or "transcripts" or "onyx", ..] => CliRoute.Server,
        ["remote", "connect" or "list" or "disconnect", ..] => CliRoute.Server,
        ["index", "connect" or "duplicates", ..] => CliRoute.Server,
        ["library", "validate", ..] => CliRoute.Server,
        ["repo", "status", ..] => CliRoute.Server,
        ["launch", "init" or "show", ..] => CliRoute.Server,
        ["session", "wrap", ..] => CliRoute.Server,
        ["profile", "validate" or "init" or "set", ..] => CliRoute.Server,
        ["sandbox", "explain" or "show" or "exec" or "login", ..] => CliRoute.Server,
        ["review", "readiness", ..] => CliRoute.Server,
        ["todo", "note", "set" or "stop", ..] => CliRoute.Server,
        ["wf", "validate", .. var rest] when !ValidatesStoredWorkflow(rest) => CliRoute.Server,
        ["context", "pin", ..] or ["context", "page", "set" or "remove", ..] => CliRoute.Server,
        ["context", "eval", ..] when args is not [_, _, "backtest", ..] => CliRoute.Server,
        _ => CliRoute.Here,
    };

    /// <summary>
    /// Whether a verb's calls carry X-Sindri-Repo, which costs a profile read and a git call (#3727). The workflow reads don't: their routes never read the caller's repo. Every other verb does.
    /// </summary>
    /// <param name="args">The command line.</param>
    /// <returns>False for a verb that skips the lookup.</returns>
    internal static bool NamesRepo(string[] args) => args is not ["wf", "list" or "show" or "runs" or "run-show" or "wait" or "blocks" or "docs", ..];

    /// <summary>'wf validate … --slug' checks a stored workflow through the API; a graph file is checked in process.</summary>
    private static bool ValidatesStoredWorkflow(string[] rest) => rest.Contains("--slug", StringComparer.Ordinal);
}
