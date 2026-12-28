using Aw.Sindri.Core.Sessions;

namespace Aw.Sindri.Features.Chat;

/// <summary>Which observed sessions have a chat (issue 5668): Claude Code and Codex, once their session id is known.</summary>
internal static class ChatAgents
{
    private const string Codex = "codex";

    /// <summary>Whether the session's own transcript can be followed.</summary>
    /// <param name="session">The session.</param>
    /// <param name="processes">Tells which files a process has open.</param>
    /// <returns>True when it can.</returns>
    internal static bool HasChat(ObservedSession session, IProcessTable processes) =>
        session.IdKnown && IsSpoken(session.Ref.Provider.Value) && !WritesAnother(session, processes);

    private static bool IsSpoken(string provider) => string.Equals(provider, "claude-code", StringComparison.Ordinal) || string.Equals(provider, Codex, StringComparison.Ordinal);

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
