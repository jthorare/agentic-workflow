namespace Aw.Sindri.Core.Launch;

/// <summary>The variables a running agent session, or a launch of Sindri's, sets for itself. An agent that Sindri starts gets none of another's (issue 6944).</summary>
public static class SessionMarks
{
    /// <summary>The variable Claude Code sets in everything it starts.</summary>
    public const string ClaudeSession = "CLAUDECODE";

    /// <summary>What Claude Code gives a plugin's processes.</summary>
    public const string PluginPrefix = "CLAUDE_PLUGIN_";

    /// <summary>Gets the names only a session or a launch sets.</summary>
    public static IReadOnlyList<string> Always { get; } = [];

    /// <summary>Gets the names a person may set for themselves too: a mark only beside <see cref="ClaudeSession"/>.</summary>
    public static IReadOnlyList<string> FromAClaudeSession { get; } = [];

    /// <summary>Which of an environment's names are marks.</summary>
    /// <param name="names">The names the environment has.</param>
    /// <returns>Those to drop.</returns>
    public static IReadOnlyList<string> Of(IReadOnlyCollection<string> names) => throw new NotSupportedException(string.Join(',', names));
}
