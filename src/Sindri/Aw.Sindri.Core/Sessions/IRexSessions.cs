using Aw.Kernel;

namespace Aw.Sindri.Core.Sessions;

/// <summary>Focuses one Rex block (boards spec D6): the Rex CLI behind a port. A block id has passed <see cref="RexBlockId"/> before it gets here.</summary>
public interface IRexSessions
{
    /// <summary>Asks Rex to focus <paramref name="block"/>: probes `rex version`, reads the block's top-level session id, then focuses it.</summary>
    /// <param name="block">The block id, already checked with <see cref="RexBlockId.IsValid(string?)"/>.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The session id Rex gave, or SND-BOARD-005 when Rex can't focus it.</returns>
    public ValueTask<Result<string>> Focus(string block, CancellationToken cancellationToken);

    /// <summary>Opens (or reuses and focuses) a Rex session attached to a live tmux session.</summary>
    /// <param name="label">The Rex session label, already checked with <see cref="RexBlockId.IsValid(string?)"/>.</param>
    /// <param name="socket">The tmux socket name (when <paramref name="socketIsPath"/> is false) or socket path.</param>
    /// <param name="socketIsPath">True when <paramref name="socket"/> is a filesystem path passed to <c lang="text">tmux -S</c>; false for a named server passed to <c lang="text">tmux -L</c>.</param>
    /// <param name="tmuxSession">The tmux session name, already checked with <see cref="RexBlockId.IsValid(string?)"/>.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The Rex block and session ids, or SND-BOARD-005 when Rex can't open or focus it.</returns>
    public ValueTask<Result<RexOpenedBlock>> OpenTmux(string label, string socket, bool socketIsPath, string tmuxSession, CancellationToken cancellationToken);
}
