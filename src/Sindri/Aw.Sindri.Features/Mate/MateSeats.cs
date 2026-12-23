using Aw.Sindri.Core.Mate;
using Aw.Sindri.Core.Sessions;

namespace Aw.Sindri.Features.Mate;

/// <summary>
/// Tells which observed agent session is the Mate. The list of sessions is some seconds old and holds every Sindri's sessions on this computer, so it only names
/// candidates: the terminal itself says whether a candidate's process runs in it now.
/// </summary>
/// <param name="snapshot">The observed sessions.</param>
/// <param name="terminal">Tells whether a process runs in the Mate's terminal right now.</param>
/// <param name="processes">Tells which processes run, and which files one has open.</param>
/// <param name="clock">Spaces out the questions to Rex.</param>
/// <param name="rex">Knows the Mate's Rex block.</param>
internal sealed class MateSeats(ISessionSnapshot snapshot, IMateTerminal terminal, IProcessTable processes, TimeProvider clock, IMateRexHost? rex = null)
{
    private const string Codex = "codex";

    // why: a question to Rex starts three processes, and an open chat asks every second
    private static readonly TimeSpan _askRexEvery = TimeSpan.FromSeconds(5);

    private RexAnswer? _rexSaid;

    /// <summary>The Mate for a read: Rex is asked again only when the block it named has no session any more.</summary>
    /// <param name="cancellationToken">Cancels the questions.</param>
    /// <returns>The Mate, or null when no observed session is it for sure.</returns>
    internal async ValueTask<MateAgent?> Now(CancellationToken cancellationToken)
    {
        if (!Observed(static s => s.Host.RexBlock is not null).Any())
        {
            return await InTmux(cancellationToken).ConfigureAwait(false);
        }

        var said = Volatile.Read(ref _rexSaid);
        if (said?.Block is { } block && await InRex(block, cancellationToken).ConfigureAwait(false) is { } known)
        {
            return known;
        }

        return said is not null && clock.GetUtcNow() - said.At < _askRexEvery
            ? said.Block is null ? await InTmux(cancellationToken).ConfigureAwait(false) : null
            : await Fresh(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>The Mate for a send: Rex is always asked.</summary>
    /// <param name="cancellationToken">Cancels the questions.</param>
    /// <returns>The Mate, or null when no observed session is it for sure.</returns>
    internal async ValueTask<MateAgent?> Fresh(CancellationToken cancellationToken)
    {
        var block = rex is null ? null : await rex.Find(cancellationToken).ConfigureAwait(false);
        Volatile.Write(ref _rexSaid, new RexAnswer(block, clock.GetUtcNow()));

        // why: with a Mate in Rex, a tmux session of the same name is an old one
        return block is null ? await InTmux(cancellationToken).ConfigureAwait(false) : await InRex(block, cancellationToken).ConfigureAwait(false);
    }

    // The oldest agent in the pane is the Mate: an agent that the Mate starts runs in the same terminal, and it started later.
    private async ValueTask<MateAgent?> InTmux(CancellationToken cancellationToken)
    {
        foreach (var session in Observed(static s => IsMine(s.Host.Tmux?.SocketKind, s.Host.Tmux?.Session)))
        {
            if (await terminal.IsThere(new MateTarget(Rex: null, session.Pid, session.StartTicks), cancellationToken).ConfigureAwait(false))
            {
                return Seat(session, rexBlock: null);
            }
        }

        return null;
    }

    private async ValueTask<MateAgent?> InRex(MateRexBlock block, CancellationToken cancellationToken)
    {
        List<ObservedSession> there = [];
        foreach (var session in Observed(s => string.Equals(s.Host.RexBlock, block.Block, StringComparison.Ordinal)))
        {
            if (await terminal.IsThere(new MateTarget(block, session.Pid, session.StartTicks), cancellationToken).ConfigureAwait(false))
            {
                there.Add(session);
            }
        }

        return there.Count == 0 || (there.Count > 1 && !StartedAll(there[0], there.Skip(1), cancellationToken)) ? null : Seat(there[0], block);
    }

    // Sindri's own tmux server, and the Mate's session in it.
    private static bool IsMine(string? socketKind, string? session) =>
        string.Equals(socketKind, "sindri", StringComparison.Ordinal) && string.Equals(session, MateSession.Name, StringComparison.Ordinal);

    // why: Rex doesn't say which process its block holds, so of several agents in it only the one that started the others is the Mate
    private bool StartedAll(ObservedSession first, IEnumerable<ObservedSession> rest, CancellationToken cancellationToken)
    {
        var table = processes.Read(cancellationToken);
        return table.IsSuccess && rest.All(s => PreviewRules.InPane(s.Pid, s.StartTicks, first.Pid, table.Value));
    }

    // only these agents have a transcript that can be followed, once their session id is known
    private MateAgent? Seat(ObservedSession session, MateRexBlock? rexBlock) =>
        session.IdKnown && HasChat(session.Ref.Provider.Value) && !WritesAnother(session) ? new MateAgent(session, rexBlock) : null;

    private static bool HasChat(string provider) => string.Equals(provider, "claude-code", StringComparison.Ordinal) || string.Equals(provider, Codex, StringComparison.Ordinal);

    // why: Codex's session id can come from a state file that any agent may write, and that must not open another session's transcript
    private bool WritesAnother(ObservedSession session)
    {
        if (!string.Equals(session.Ref.Provider.Value, Codex, StringComparison.Ordinal))
        {
            return false;
        }

        List<string> written = [.. processes.OpenFiles(session.Pid).Where(static f => f[(f.LastIndexOf('/') + 1)..].StartsWith("rollout-", StringComparison.Ordinal))];
        return written.Count > 0 && !written.Exists(f => f.Contains(session.Ref.Id.Value, StringComparison.OrdinalIgnoreCase));
    }

    // Every agent in the terminal, oldest first, also one without a chat: without the Mate in the list, a helper it started would be taken for it.
    private IEnumerable<ObservedSession> Observed(Func<ObservedSession, bool> inTerminal) => (snapshot.Current?.Sessions ?? []).Where(inTerminal).OrderBy(static s => s.StartTicks);

    private sealed record RexAnswer(MateRexBlock? Block, DateTimeOffset At);
}
