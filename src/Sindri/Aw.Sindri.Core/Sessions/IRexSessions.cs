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
}
