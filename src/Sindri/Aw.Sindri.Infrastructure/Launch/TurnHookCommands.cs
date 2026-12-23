using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Infrastructure.Launch;

/// <summary>
/// The shell commands a Step session's hooks run to tell Sindri when its turn ends (the Stop hook touches launches/&lt;launch&gt;.turn-ended; StopFailure touches .turn-failed) and starts (a prompt or a tool call deletes those
/// files), so a session that ends its turn with no report can be ended as idle and one an API error stopped can be nudged first. A tool call in flight is marked (.tool-running, from PreToolUse until PostToolUse, PostToolUseFailure
/// or the turn's end), so a long build is never taken for an idle session. A skill block's session also marks each prompt (.prompted). The commands never fail the hook, print nothing but the prompt hook's reminder of a standing question, and do nothing outside a launch (no
/// AW_SINDRI_LAUNCH or AW_SINDRI_HOME). Claude Code reads them from its settings file; Codex from the worktree's '.codex/hooks.json' (<see cref="CodexTurnHooks"/>).
/// </summary>
internal static class TurnHookCommands
{
    private const string Prefix = "\"$AW_SINDRI_HOME/" + LaunchFiles.Directory + "/$AW_SINDRI_LAUNCH";
    private const string Ended = Prefix + LaunchFiles.TurnEndedSuffix + "\"";
    private const string Failed = Prefix + LaunchFiles.TurnFailedSuffix + "\"";
    private const string Tool = Prefix + LaunchFiles.ToolRunningSuffix + "\"";
    private const string Prompted = Prefix + LaunchFiles.PromptedSuffix + "\"";
    private const string Guard = "if [ -n \"$AW_SINDRI_LAUNCH\" -a -n \"$AW_SINDRI_HOME\" ]; then ";
    // why: inside macOS Seatbelt $AW_SINDRI_HOME/launches already exists as a symlink under a denied parent, so checking -d first avoids mkdir -p failing EPERM on the parent.
    private const string MakeDirectory = "[ -d \"$AW_SINDRI_HOME/" + LaunchFiles.Directory + "\" ] || mkdir -p \"$AW_SINDRI_HOME/" + LaunchFiles.Directory + "\"; ";

    /// <summary>The turn ended: mark it, and no tool is running.</summary>
    internal static string Stop => Run(MakeDirectory + "touch " + Ended + "; rm -f " + Tool);

    /// <summary>
    /// Antigravity's Stop hook fires both when a turn truly finishes (fullyIdle=true) and when the parent pauses
    /// after spawning background subagents/tasks (terminationReason=NO_TOOL_CALL with fullyIdle false or omitted).
    /// Only mark .turn-ended when fullyIdle is true, on non-NO_TOOL_CALL terminations (e.g. ERROR), or on empty stdin,
    /// so pausing for subagents never triggers a false Needs-you alert.
    /// </summary>
    internal static string StopWhenFullyIdle =>
        Run(MakeDirectory
            + "body=$(cat 2>/dev/null || true); "
            + "case \"$body\" in "
            + "*'\"terminationReason\":\"NO_TOOL_CALL\"'*|*'\"terminationReason\": \"NO_TOOL_CALL\"'*) "
            + "case \"$body\" in *'\"fullyIdle\":true'*|*'\"fullyIdle\": true'*) touch " + Ended + " ;; esac ;; "
            + "*) touch " + Ended + " ;; "
            + "esac; rm -f " + Tool);

    /// <summary>
    /// An API error ended the turn. The hook's stdin names it: a usage or billing limit is written into the file, so the engine can continue the work on another agent. The pattern is the bare
    /// JSON field; the same text quoted inside a message is escaped and never matches. Codex has no such hook.
    /// </summary>
    internal static string StopFailure =>
        Run(MakeDirectory
            + "case \"$(cat 2>/dev/null)\" in "
            + "*'\"error\":\"rate_limit\"'*|*'\"error\": \"rate_limit\"'*|*'\"error\":\"billing_error\"'*|*'\"error\": \"billing_error\"'*) printf " + LaunchFiles.TurnLimitMark + " > " + Failed + " ;; "
            + "*) : > " + Failed + "; touch " + Failed + " ;; "
            + "esac; rm -f " + Tool);

    // why: an owner who types the answer into the terminal sends no other words, so the prompt hook says where the result goes (issue 5956). Claude Code and Codex
    // add a prompt hook's plain output to the agent's context. A result that asks nothing, or no result, says nothing.
    private const string Remind = "if grep -qE '\"(waiting|report)\"' \"$AW_RESULT_FILE\" 2>/dev/null; then case \"$(cat 2>/dev/null)\" in *\"$AW_RESULT_FILE\"*) ;; *) echo \"Your result file still asks the owner. If this message answers it, "
        + "overwrite $AW_RESULT_FILE with your final result JSON, without a waiting key, before you end the turn.\" ;; esac; fi";

    /// <summary>A prompt started a turn: the end markers go; a skill block's session also marks the prompt and is reminded of a question its result file still asks.</summary>
    /// <param name="markers">True for a skill block's session.</param>
    /// <returns>The command.</returns>
    internal static string Prompt(bool markers) => Run(markers ? MakeDirectory + "rm -f " + Ended + "; rm -f " + Failed + "; touch " + Prompted + "; " + Remind : "rm -f " + Ended + "; rm -f " + Failed);

    /// <summary>
    /// Antigravity's PreInvocation fires before every model call in a turn, not only on user prompt submission.
    /// Touch .prompted only when a previous turn ended (.turn-ended or .turn-failed exists) so mid-turn LLM calls
    /// after writing result.json never push .prompted past result.json's mtime and strand SkillNodeWatching in Working.
    /// </summary>
    internal static string PromptAfterTurnEnd =>
        Run(MakeDirectory + "if [ -e " + Ended + " -o -e " + Failed + " ]; then touch " + Prompted + "; rm -f " + Ended + " " + Failed + "; fi");

    /// <summary>A tool call starts: the turn is running again, and a tool is in flight.</summary>
    internal static string PreTool => Run(MakeDirectory + "rm -f " + Ended + "; rm -f " + Failed + "; touch " + Tool);

    /// <summary>A tool call returned or failed.</summary>
    internal static string PostTool => Run("rm -f " + Tool);

    /// <summary>The same command printing <paramref name="json"/> on stdout before exiting 0 (Antigravity's PreToolUse denies any tool call when a hook prints nothing or '{}').</summary>
    /// <param name="command">A command built by this class.</param>
    /// <param name="json">The single-line JSON document to print (must contain no single quotes).</param>
    /// <returns>The command with the stdout print before exit 0.</returns>
    internal static string Printing(string command, string json) =>
        command.EndsWith("; exit 0", StringComparison.Ordinal)
            ? $"{command[..^"; exit 0".Length]}; printf '%s\\n' '{json}'; exit 0"
            : $"{command}; printf '%s\\n' '{json}'; exit 0";

    private static string Run(string commands) => Guard + commands + "; fi; exit 0";
}
