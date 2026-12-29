using System.Text.RegularExpressions;
using Aw.Sindri.Core.Sessions;

namespace Aw.Sindri.Core.Launches;

/// <summary>The usage limits of the one-off sessions Sindri started: they have no launch, so no hook of Sindri's marks one and the agent's own records are read.</summary>
internal static partial class OneOffLimits
{
    // why: a one-off runs as 'sindri-<actId>' on the Sindri tmux server; a session with a guessed id has no records of its own
    [GeneratedRegex(@"\Asindri-[a-z0-9]{8,32}\z", RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Name { get; }

    internal static IReadOnlyList<SessionRow> Add(IReadOnlyList<SessionRow> rows, IReadOnlyList<ObservedSession> sessions, IClaudeLimits? claude, ICodexLimits? codex)
    {
        var started = new Dictionary<string, ObservedSession>(StringComparer.Ordinal);
        foreach (var session in sessions.Where(IsOneOff))
        {
            started[session.Ref.ToString()] = session;
        }

        if (started.Count == 0)
        {
            return rows;
        }

        var turns = CodexTurns(started.Values, codex);
        return [.. rows.Select(row => started.TryGetValue(row.Ref, out var session) ? Limited(row, session, claude, turns) : row)];
    }

    private static bool IsOneOff(ObservedSession session) =>
        session is { LaunchId: null, IdKnown: true, Host.Tmux: { SocketKind: "sindri", Session: { } name } } && Name.IsMatch(name);

    // why: one walk of Codex's records for the whole list
    private static IReadOnlyList<CodexTurn> CodexTurns(IEnumerable<ObservedSession> sessions, ICodexLimits? codex)
    {
        var asked = sessions.Where(static s => s.Ref.Provider.Value == "codex" && s is { Cwd: not null, StartedAt: not null }).ToList();
        return codex is null || asked.Count == 0 || asked.Min(static s => s.StartedAt) is not { } since
            ? []
            : codex.Turns(asked.Select(static s => s.Cwd).OfType<string>().ToHashSet(StringComparer.Ordinal), since);
    }

    private static SessionRow Limited(SessionRow row, ObservedSession session, IClaudeLimits? claude, IReadOnlyList<CodexTurn> turns)
    {
        var (at, own) = session.Ref.Provider.Value switch
        {
            "claude-code" => (claude?.LimitedAt(session.Ref.Id), false),
            "codex" => Codex(session, turns),
            _ => (null, false),
        };

        // why: a resumed conversation can still end on a limit of an earlier run
        return at is { } limited && !(limited < session.StartedAt) ? row with { LimitedSince = limited, LimitOnOwnAccount = own } : row;
    }

    private static (DateTimeOffset? At, bool Own) Codex(ObservedSession session, IReadOnlyList<CodexTurn> turns)
    {
        var turn = turns.FirstOrDefault(t => string.Equals(t.SessionId, session.Ref.Id.Value, StringComparison.Ordinal));
        return (turn?.LimitedAt, turn?.OwnAccount ?? false);
    }
}
