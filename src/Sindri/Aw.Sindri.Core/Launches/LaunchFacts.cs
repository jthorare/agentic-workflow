using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Sandbox;
using Aw.Sindri.Core.Sessions;
using Aw.Sindri.Core.Text;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Core.Launches;

/// <summary>The launch steps, sandboxes and names behind the sessions a read shows: one place for the three, so a reader needs one dependency.</summary>
/// <param name="launches">The 'launches' view.</param>
/// <param name="sandboxes">Reads a launch's sandbox.</param>
/// <param name="views">The views with the runs and the cards.</param>
/// <param name="scrubber">Cleans a name before it is shown.</param>
/// <param name="files">The launch marker files, which say that a session left work running or stopped on a usage limit.</param>
/// <param name="codex">Reads Codex's records, for it has no hook that marks a limit; null never finds a Codex limit.</param>
/// <param name="claude">Reads the transcript of a Claude Code session with no launch; null never finds its limit.</param>
public sealed class LaunchFacts(ILaunchViews launches, ISessionSandboxes sandboxes, IViewReader views, ITextScrubber scrubber, ILaunchFiles files, ICodexLimits? codex = null, IClaudeLimits? claude = null)
{
    /// <summary>The row of a live session with what its launch's files say: <see cref="SessionRow.BackgroundSince"/> when it is idle and work of its own still runs, and <see cref="SessionRow.LimitedSince"/>.</summary>
    /// <param name="row">The row.</param>
    /// <returns>The row.</returns>
    public SessionRow WithOwnWork(SessionRow row) => WithOwnWork([row])[0];

    /// <summary><see cref="WithOwnWork(SessionRow)"/> for a list, with one walk of Codex's records for all of it.</summary>
    /// <param name="rows">The rows.</param>
    /// <returns>The rows, in their order.</returns>
    public IReadOnlyList<SessionRow> WithOwnWork(IReadOnlyList<SessionRow> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);
        var notes = CodexNotes(rows);
        IReadOnlyList<CodexTurn> turns = codex is null || notes.Count == 0
            ? []
            : codex.Turns(notes.Values.Select(static n => n.Worktree).ToHashSet(StringComparer.Ordinal), notes.Values.Min(static n => n.Since));
        return [.. rows.Select(row => WithFiles(row, notes, turns))];
    }

    /// <summary>The rows with <see cref="SessionRow.LimitedSince"/> for the one-off sessions Sindri started, which have no launch files to say it.</summary>
    /// <param name="rows">The rows.</param>
    /// <param name="sessions">The observed sessions the rows were made from.</param>
    /// <returns>The rows, in their order.</returns>
    public IReadOnlyList<SessionRow> WithOneOffLimits(IReadOnlyList<SessionRow> rows, IReadOnlyList<ObservedSession> sessions) =>
        claude is null && sessions.Count == 0 ? rows : throw new NotSupportedException("one-off limits are not read yet");

    // why: a session at work has started a turn since any limit, and its records are not worth reading
    private Dictionary<LaunchId, LaunchSessionNote> CodexNotes(IReadOnlyList<SessionRow> rows)
    {
        var notes = new Dictionary<LaunchId, LaunchSessionNote>();
        foreach (var row in rows)
        {
            if (row is { LaunchId: { } launch } && row.State != SessionState.Running && files.SessionNote(launch) is { } note && string.Equals(note.Agent, "codex", StringComparison.Ordinal))
            {
                notes[launch] = note;
            }
        }

        return notes;
    }

    private SessionRow WithFiles(SessionRow row, Dictionary<LaunchId, LaunchSessionNote> notes, IReadOnlyList<CodexTurn> turns)
    {
        if (row.LaunchId is not { } launch)
        {
            return row;
        }

        var shown = row with { BackgroundSince = row.State == SessionState.Idle ? files.OwnWorkSince(launch) : null };
        if (row.State == SessionState.Running)
        {
            return shown;
        }

        return notes.TryGetValue(launch, out var note)
            ? WithCodexLimit(shown, note, turns)
            : shown with { LimitedSince = files.TurnLimitAt(launch) };
    }

    // why: the newest record of this session decides; with no id known, the newest in its worktree
    private static SessionRow WithCodexLimit(SessionRow row, LaunchSessionNote note, IReadOnlyList<CodexTurn> turns)
    {
        var turn = turns.FirstOrDefault(t => string.Equals(t.Worktree, note.Worktree, StringComparison.Ordinal) && (!row.IdKnown || string.Equals(t.SessionId, row.Id.Value, StringComparison.Ordinal)));
        return turn?.LimitedAt is { } at && at >= note.Since ? row with { LimitedSince = at, LimitOnOwnAccount = turn.OwnAccount } : row;
    }

    /// <summary><see cref="LaunchSteps.Of"/>.</summary>
    /// <param name="ids">The launches the sessions about to be served name.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>The steps by launch id.</returns>
    public ValueTask<IReadOnlyDictionary<LaunchId, LaunchStep>> Steps(IEnumerable<LaunchId> ids, CancellationToken cancellationToken) =>
        LaunchSteps.Of(launches, ids, cancellationToken);

    /// <summary><see cref="LaunchSandboxes.Of"/>.</summary>
    /// <param name="ids">The launches the sessions about to be served name.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>The sandboxes by launch id.</returns>
    public ValueTask<IReadOnlyDictionary<LaunchId, SessionSandbox>> Sandboxes(IEnumerable<LaunchId> ids, CancellationToken cancellationToken) =>
        LaunchSandboxes.Of(launches, sandboxes, ids, cancellationToken);

    /// <summary><see cref="LaunchNames.Of"/>.</summary>
    /// <param name="steps">The steps of those launches.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>The names by launch id.</returns>
    public ValueTask<IReadOnlyDictionary<LaunchId, string>> Names(IReadOnlyDictionary<LaunchId, LaunchStep> steps, CancellationToken cancellationToken) =>
        LaunchNames.Of(views, scrubber, steps, cancellationToken);
}
