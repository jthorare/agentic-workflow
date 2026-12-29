using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Infrastructure.Launch;

/// <summary>
/// The shell commands a Step session's hooks run to tell Sindri when its turn ends (the Stop hook touches launches/&lt;launch&gt;.turn-ended; StopFailure touches .turn-failed) and starts (a prompt or a tool call deletes those
/// files), so a session that ends its turn with no report can be ended as idle and one an API error stopped can be nudged first. A tool call in flight is marked (.tool-running, from PreToolUse until PostToolUse, PostToolUseFailure
/// or the turn's end), so a long build is never taken for an idle session. A skill block's session also marks each prompt (.prompted) and the owner's own ones (.owner-prompted). The commands never fail the hook, print nothing but the prompt hook's reminder of a standing question, and do nothing outside a launch (no
/// AW_SINDRI_LAUNCH or AW_SINDRI_HOME). Claude Code reads them from its settings file; Codex from the worktree's '.codex/hooks.json' (<see cref="CodexTurnHooks"/>).
/// </summary>
internal static class TurnHookCommands
{
    private const string Prefix = "\"$AW_SINDRI_HOME/" + LaunchFiles.Directory + "/$AW_SINDRI_LAUNCH";
    private const string Ended = Prefix + LaunchFiles.TurnEndedSuffix + "\"";
    private const string Failed = Prefix + LaunchFiles.TurnFailedSuffix + "\"";
    private const string Tool = Prefix + LaunchFiles.ToolRunningSuffix + "\"";
    private const string Background = Prefix + LaunchFiles.BackgroundWorkSuffix + "\"";
    private const string Since = Prefix + LaunchFiles.BackgroundSinceSuffix + "\"";
    private const string Prompted = Prefix + LaunchFiles.PromptedSuffix + "\"";
    private const string OwnerPrompted = Prefix + LaunchFiles.OwnerPromptedSuffix + "\"";
    private const string SindriLine = Prefix + LaunchFiles.SindriLineSuffix + "\"";
    private const string SindriPrompted = Prefix + LaunchFiles.SindriPromptedSuffix + "\"";

    // how Claude Code's StopFailure input names a limit or a local-proxy outage (no account left for the model), as the pattern of a shell 'case'
    private const string LimitPattern =
        "*'\"error\":\"rate_limit\"'*|*'\"error\": \"rate_limit\"'*"
        + "|*'\"error\":\"billing_error\"'*|*'\"error\": \"billing_error\"'*"
        + "|*'\"error_details\":\"API Error: 400'*'unknown provider for model'*"
        + "|*'\"error_details\": \"API Error: 400'*'unknown provider for model'*"
        + "|*'\"error_details\":\"400'*'unknown provider for model'*"
        + "|*'\"error_details\": \"400'*'unknown provider for model'*"
        + "|*'\"last_assistant_message\":\"API Error: 400'*'unknown provider for model'*"
        + "|*'\"last_assistant_message\": \"API Error: 400'*'unknown provider for model'*";

    /// <summary>What every command starts with, so <see cref="CodexTurnHooks"/> knows a file an older Sindri wrote.</summary>
    internal const string Guard = "if [ -n \"$AW_SINDRI_LAUNCH\" -a -n \"$AW_SINDRI_HOME\" ]; then ";
    // why: inside macOS Seatbelt $AW_SINDRI_HOME/launches already exists as a symlink under a denied parent, so checking -d first avoids mkdir -p failing EPERM on the parent.
    private const string MakeDirectory = "[ -d \"$AW_SINDRI_HOME/" + LaunchFiles.Directory + "\" ] || mkdir -p \"$AW_SINDRI_HOME/" + LaunchFiles.Directory + "\"; ";

    // why: Claude Code puts 'background_tasks' on the Stop hook's stdin, the commands and agents that still run (issue 6198). The pattern is the bare JSON field with a first entry;
    // the same text quoted inside a message is escaped and never matches. An agent that reads none (Codex) never gets the mark.
    // '.background-since' is written only when absent, so its time is when the wait began (issue 6245).
    private const string MarkBackground = "case \"$(cat 2>/dev/null)\" in *'\"background_tasks\":[{'*|*'\"background_tasks\": [{'*) touch " + Background + "; [ -e " + Since + " ] || touch " + Since
        + " ;; *) rm -f " + Background + " " + Since + " ;; esac; ";

    /// <summary>The session reports its start.</summary>
    internal static string Started => Run(MakeDirectory + "touch " + Prefix + LaunchFiles.StartedSuffix + "\" 2>/dev/null");

    /// <summary>Touches the file at a full path, for a session that has no launch variables. It never fails the hook.</summary>
    internal static string Touch(string path) => "touch " + Quoted(path) + " 2>/dev/null; exit 0";

    /// <summary>Touches the file at a full path when the failed turn's hook input names a usage or billing limit. It never fails the hook.</summary>
    internal static string TouchAtLimit(string path) => "case \"$(cat 2>/dev/null)\" in " + LimitPattern + ") touch " + Quoted(path) + " 2>/dev/null ;; esac; exit 0";

    /// <summary>Removes the file at a full path. It never fails the hook.</summary>
    internal static string Remove(string path) => "rm -f " + Quoted(path) + " 2>/dev/null; exit 0";

    private static string Quoted(string path) => "'" + path.Replace("'", "'\\''", StringComparison.Ordinal) + "'";

    /// <summary>A resumed session is ready and waits at its prompt, which is the end of a turn for whoever waits to type. It runs no background work yet.</summary>
    internal static string Resumed => Run(MakeDirectory + "touch " + Ended + "; rm -f " + Background + " " + Since);

    /// <summary>The turn ended: mark it, and no tool is running. Background work still running is marked first, so the idle sweep never sees the one without the other.</summary>
    internal static string Stop => Run(MakeDirectory + MarkBackground + "touch " + Ended + "; rm -f " + Tool);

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
            + LimitPattern + ") printf " + LaunchFiles.TurnLimitMark + " > " + Failed + " ;; "
            + "*) : > " + Failed + "; touch " + Failed + " ;; "
            + "esac; rm -f " + Tool + " " + Background + " " + Since);

    // why: Claude Code also runs the prompt hook for a background task's notice, another session's message and a notice about one, and neither answers the owner's question (issue 5956). The text is matched where the
    // hook's JSON starts it, so a prompt that quotes such a tag is still the owner's.
    private const string Automatic = "printf '%s' \"$body\" | grep -E '\"prompt\": ?\"(<(task-notification|cross-session-message|agent-message|teammate-message|system-reminder)|Another Claude session sent a message|\\[Cross-session (idle|delivery) notice\\])' >/dev/null 2>&1";

    // why: a line Sindri types by itself (a column's skill, issue 6782) is nobody's prompt. It holds no quote or backslash, so the hook's JSON has it as it is
    private const string Sindris = "[ -e " + SindriLine + " ] && line=$(cat " + SindriLine + ") && printf '%s' \"$body\" | grep -qF -e \"\\\"prompt\\\":\\\"$line\\\"\" -e \"\\\"prompt\\\": \\\"$line\\\"\"";

    // The result file still asks the owner: a 'waiting' text, or a report that is not done.
    private const string Asks = "grep -qE '\"waiting\"[[:space:]]*:[[:space:]]*\"[^\"]|\"kind\"[[:space:]]*:[[:space:]]*\"(waiting|blocked|ready_local)\"' \"$AW_RESULT_FILE\" 2>/dev/null";

    // why: an owner who types the answer into the terminal sends no other words, so the prompt hook says where the result goes (issue 5956). Claude Code and Codex
    // add a prompt hook's plain output to the agent's context.
    private const string Remind = "if " + Asks + "; then case \"$body\" in *\"$AW_RESULT_FILE\"*) ;; *) echo \"Your result file still asks the owner. If this message answers it, "
        + "overwrite $AW_RESULT_FILE with your final result JSON, without a waiting key, before you end the turn.\" ;; esac; fi";

    // why: the text names the variable, not its value, so no path can break the JSON
    private const string AntigravityReminder = """{"injectSteps":[{"systemMessage":{"systemMessage":"The result file that $AW_RESULT_FILE names still asks the owner. If the last message answers it, overwrite that file with your final result JSON, without a waiting key, before you end the turn."}}]}""";

    /// <summary>A prompt started a turn: the end markers go; a skill block's session also marks the prompt, and one the owner sent is marked as theirs and reminded of a question the result file still asks.</summary>
    /// <param name="markers">True for a skill block's session.</param>
    /// <returns>The command.</returns>
    internal static string Prompt(bool markers) =>
        Run(markers
            ? MakeDirectory + "rm -f " + Ended + "; rm -f " + Failed + "; touch " + Prompted + "; body=$(cat 2>/dev/null || true); if " + Sindris + "; then rm -f " + SindriLine + "; touch " + SindriPrompted + "; elif ! " + Automatic + "; then touch " + OwnerPrompted + "; " + Remind + "; fi"
            : "rm -f " + Ended + "; rm -f " + Failed);

    /// <summary>
    /// Antigravity's PreInvocation fires before every model call in a turn, not only on user prompt submission.
    /// Touch .prompted only when a previous turn ended (.turn-ended or .turn-failed exists) so mid-turn LLM calls
    /// after writing result.json never push .prompted past result.json's mtime and strand SkillNodeWatching in Working.
    /// That first call is the owner's prompt too: a turn counts as ended only once no background task runs. It prints the reminder of a standing question, and '{}' otherwise.
    /// </summary>
    internal static string PromptAfterTurnEnd =>
        "said='{}'; " + Guard + MakeDirectory + "if [ -e " + Ended + " -o -e " + Failed + " ]; then touch " + Prompted + " " + OwnerPrompted + "; rm -f " + Ended + " " + Failed
        + "; if " + Asks + "; then said='" + AntigravityReminder + "'; fi; fi; fi; printf '%s\\n' \"$said\"; exit 0";

    /// <summary>A tool call starts: the turn is running again, a tool is in flight, and any wait for background work is over.</summary>
    internal static string PreTool => Run(MakeDirectory + "rm -f " + Ended + "; rm -f " + Failed + "; rm -f " + Since + "; touch " + Tool);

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
