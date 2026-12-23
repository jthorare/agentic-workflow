using Aw.Sindri.Core.Mate;
using Aw.Sindri.Core.Sessions;

namespace Aw.Sindri.Features.Mate;

/// <summary>Tells which observed agent session is the Mate, by where it runs: the Mate's Rex block, or its tmux session on Sindri's own server.</summary>
/// <param name="snapshot">The observed sessions.</param>
/// <param name="terminal">Tells whether a process runs in the Mate's terminal right now.</param>
/// <param name="processes">Tells which files a process has open.</param>
/// <param name="clock">Spaces out the questions to Rex.</param>
/// <param name="rex">Knows the Mate's Rex block.</param>
internal sealed class MateSeats(ISessionSnapshot snapshot, IMateTerminal terminal, IProcessTable processes, TimeProvider clock, IMateRexHost? rex = null)
{
    // why: a question to Rex starts three processes, and an open chat asks every second
    private static readonly TimeSpan _askRexEvery = TimeSpan.FromSeconds(5);

    private RexAnswer? _rexSaid = terminal is null || processes is null ? throw new ArgumentNullException(nameof(terminal)) : null;

    /// <summary>The Mate for a read: Rex is asked again only when the block it named has no session any more.</summary>
    /// <param name="cancellationToken">Cancels the question to Rex.</param>
    /// <returns>The Mate, or null when no observed session is it.</returns>
    internal async ValueTask<MateSeat?> Now(CancellationToken cancellationToken)
    {
        if (!Chats().Any(static s => s.Host.RexBlock is not null))
        {
            return InTmux();
        }

        var said = Volatile.Read(ref _rexSaid);
        if (InRex(said?.Block) is { } known)
        {
            return known;
        }

        return said is not null && clock.GetUtcNow() - said.At < _askRexEvery ? InTmux() : await Fresh(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>The Mate for a send: Rex is always asked.</summary>
    /// <param name="cancellationToken">Cancels the question to Rex.</param>
    /// <returns>The Mate, or null when no observed session is it.</returns>
    internal async ValueTask<MateSeat?> Fresh(CancellationToken cancellationToken)
    {
        var block = rex is null ? null : await rex.Find(cancellationToken).ConfigureAwait(false);
        Volatile.Write(ref _rexSaid, new RexAnswer(block, clock.GetUtcNow()));

        // why: with a Mate in Rex, a tmux session of the same name is an old one
        return block is null ? InTmux() : InRex(block);
    }

    private MateSeat? InRex(MateRexBlock? block) =>
        block is not null && First(s => string.Equals(s.Host.RexBlock, block.Block, StringComparison.Ordinal)) is { } session ? new MateSeat(session, block) : null;

    private MateSeat? InTmux() =>
        First(static s => s.Host.Tmux is { SocketKind: "sindri", Session: MateSession.Name }) is { } session ? new MateSeat(session, Rex: null) : null;

    // why: an agent that the Mate starts runs in the same terminal, and it started later
    private ObservedSession? First(Func<ObservedSession, bool> isThere) => Chats().Where(isThere).MinBy(static s => s.StartTicks);

    // the agents whose transcript can be followed, once their session id is known
    private IEnumerable<ObservedSession> Chats() => (snapshot.Current?.Sessions ?? []).Where(static s => s is { IdKnown: true, Ref.Provider.Value: "claude-code" or "codex" });

    private sealed record RexAnswer(MateRexBlock? Block, DateTimeOffset At);
}
