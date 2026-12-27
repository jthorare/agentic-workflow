namespace Aw.Sindri.Core.Launch;

/// <summary>The variables a running agent session, or a launch of Sindri's, sets for itself. An agent that Sindri starts gets none of another's (issue 6944).</summary>
public static class SessionMarks
{
    /// <summary>The variable Claude Code sets in everything it starts.</summary>
    public const string ClaudeSession = "CLAUDECODE";

    /// <summary>What Claude Code gives a plugin's processes.</summary>
    public const string PluginPrefix = "CLAUDE_PLUGIN_";

    /// <summary>Gets the names only a session or a launch sets.</summary>
    public static IReadOnlyList<string> Always { get; } =
    [
        ClaudeSession, "CLAUDE_PID", "CLAUDE_PROJECT_DIR",
        "CLAUDE_CODE_BRIDGE_SESSION_ID", "CLAUDE_CODE_CHILD_NOTES_DIR", "CLAUDE_CODE_CHILD_SESSION", "CLAUDE_CODE_ENTRYPOINT", "CLAUDE_CODE_EXECPATH",
        "CLAUDE_CODE_MESSAGING_SOCKET", "CLAUDE_CODE_MESSAGING_TOKEN", "CLAUDE_CODE_PERSONS_COREDUMP_FILTER", "CLAUDE_CODE_SESSION_ATTENDED",
        "CLAUDE_CODE_SESSION_ID", "CLAUDE_CODE_SSE_PORT", "CLAUDE_CODE_STARTER_READS_FOLDER_SETTINGS", "CLAUDE_CODE_VERSION",
        "CODEX_CI", "CODEX_SANDBOX", "CODEX_SANDBOX_NETWORK_DISABLED", "CODEX_SESSION_ID", "CODEX_THREAD_ID",
        "CURSOR_AGENT", "CURSOR_PROJECT_DIR", "CURSOR_TRANSCRIPT_PATH",
        "AW_RESULT_FILE", "AW_RESULT_SKILL",
        "AW_META_LANE", "AW_META_LANE_AGENT", "AW_META_LANE_PID", "AW_META_LANE_PROC", "AW_META_TEAM",   // a team lane is one session
        "AW_SINDRI_CHILD", "AW_SINDRI_INSTANCE", "AW_SINDRI_ITEM", "AW_SINDRI_LAUNCH", "AW_SINDRI_LAUNCH_SECRET", "AW_SINDRI_LAUNCH_SECRET_FILE", "AW_SINDRI_ONEOFF",
        LaunchEnvironment.Worktree, PrReference.BranchVariable, PrReference.HeadBranchVariable, StepEnvironment.RunDirectory,
    ];

    /// <summary>Gets the names a person may set for themselves too: a mark only beside <see cref="ClaudeSession"/>.</summary>
    public static IReadOnlyList<string> FromAClaudeSession { get; } = ["AI_AGENT", "AW_RESULT", "CLAUDE_CODE_SUBAGENT_MODEL", "CLAUDE_EFFORT"];

    /// <summary>Which of an environment's names are marks.</summary>
    /// <param name="names">The names the environment has.</param>
    /// <returns>Those to drop.</returns>
    public static IReadOnlyList<string> Of(IReadOnlyCollection<string> names)
    {
        ArgumentNullException.ThrowIfNull(names);
        var claude = names.Contains(ClaudeSession, StringComparer.Ordinal);
        return
        [
            .. names.Where(name => name.StartsWith(PluginPrefix, StringComparison.Ordinal) || Always.Contains(name, StringComparer.Ordinal)
                || (claude && FromAClaudeSession.Contains(name, StringComparer.Ordinal))),
        ];
    }
}
