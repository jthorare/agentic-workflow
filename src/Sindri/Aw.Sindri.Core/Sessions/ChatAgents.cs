namespace Aw.Sindri.Core.Sessions;

/// <summary>Which observed sessions have a chat (issue 5668): Claude Code, Codex and Antigravity, once their session id is known.</summary>
public static class ChatAgents
{
    private const string Codex = "codex";

    /// <summary>Whether the session's own transcript can be followed.</summary>
    /// <param name="session">The session.</param>
    /// <param name="processes">Tells which files a process has open.</param>
    /// <returns>True when it can.</returns>
    public static bool HasChat(ObservedSession session, IProcessTable processes)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(processes);
        return session.IdKnown && IsSpoken(session.Ref.Provider.Value) && !WritesAnother(session, processes);
    }

    /// <summary>The word for what a session is doing.</summary>
    /// <param name="state">The state.</param>
    /// <returns>'working', 'asking', 'idle' or 'unknown'.</returns>
    public static string Doing(SessionState state) => state switch
    {
        SessionState.Running => "working",
        SessionState.Asking => "asking",
        SessionState.Idle => "idle",
        SessionState.Unknown => "unknown",
        _ => "unknown",
    };

    /// <summary>Whether the text would open Claude Code's help.</summary>
    // why: only as the first key in an empty box, so a space before it makes it text
    public static bool OpensHelp(SessionRef session, string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return text.StartsWith('?') && string.Equals(session.Provider.Value, "claude-code", StringComparison.Ordinal);
    }

    private static bool IsSpoken(string provider) =>
        string.Equals(provider, "claude-code", StringComparison.Ordinal) || string.Equals(provider, Codex, StringComparison.Ordinal) || string.Equals(provider, "antigravity", StringComparison.Ordinal);

    // why: Codex's session id can come from a state file that any agent may write, and that must not open another session's transcript
    private static bool WritesAnother(ObservedSession session, IProcessTable processes)
    {
        if (!string.Equals(session.Ref.Provider.Value, Codex, StringComparison.Ordinal))
        {
            return false;
        }

        List<string> written = [.. processes.OpenFiles(session.Pid).Where(static f => f[(f.LastIndexOf('/') + 1)..].StartsWith("rollout-", StringComparison.Ordinal))];
        return written.Count > 0 && !written.Exists(f => f.Contains(session.Ref.Id.Value, StringComparison.OrdinalIgnoreCase));
    }
}
