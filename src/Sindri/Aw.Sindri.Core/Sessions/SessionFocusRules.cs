using Aw.Kernel;

namespace Aw.Sindri.Core.Sessions;

/// <summary>Pure focus input checks, live-session lookup, and copy-command fallbacks (collector spec §6.2, CO-4a).</summary>
public static class SessionFocusRules
{
    private const string WarpPrefix = "warp://session/";

    /// <summary>Finds a live session in <paramref name="current"/>, checking collector availability and <paramref name="expectStartedAt"/>.</summary>
    public static Result<ObservedSession> FindLive(SessionSnapshot? current, SessionRef reference, DateTimeOffset? expectStartedAt) =>
        current is null ? SindriErrors.SessionNotFound.With("no live session has that ref")
        : SessionRows.Unavailable(current.Problems) is { } unavailable ? unavailable
        : SessionRows.Find(current, reference) is not { } session ? SindriErrors.SessionNotFound.With("no live session has that ref")
        : expectStartedAt is { } expected && session.StartedAt != expected ? SindriErrors.SessionConflict.With("the session at that ref is a different process")
        : session;
    /// <summary>The argv to copy when Sindri can't focus <paramref name="session"/>'s terminal, or null.</summary>
    public static IReadOnlyList<string>? CopyArgv(ObservedSession session) =>
        session.Host.Tmux is { Session: { Length: > 0 } s } t ? (t.Socket is { Length: > 0 } sock && IsSafeSocket(sock) ? TmuxAttachLine.Argv(sock, s) : TmuxAttachLine.DefaultArgv(s))
        : session.Cwd is { Length: > 0 } cwd ? ["cd", cwd] : null;
    /// <summary>The plain sentence shown when focus falls back to copying a command.</summary>
    public static string CopyText(ObservedSession session, string? why = null) =>
        why is { Length: > 0 } ? $"{session.Host.Label}: {why}" : session.Host.Tmux is { Session.Length: > 0 } ? "Copy the attach command to open this tmux session" : $"Can't focus {session.Host.Label}";
    /// <summary>True when <paramref name="socket"/> is an absolute path without traversal or control characters.</summary>
    public static bool IsSafeSocket(string socket) => socket.StartsWith('/') && !socket.Contains("..", StringComparison.Ordinal) && !socket.Any(char.IsControl);
    /// <summary>True when <paramref name="url"/> has the exact form warp://session/&lt;32 lowercase hex&gt;.</summary>
    public static bool IsSafeWarpUrl(string url) => url.StartsWith(WarpPrefix, StringComparison.Ordinal) && url.Length == WarpPrefix.Length + 32 && url[WarpPrefix.Length..].All(static c => c is (>= '0' and <= '9') or (>= 'a' and <= 'f'));
}
