using Aw.Kernel;

namespace Aw.Sindri.Core.Sessions;

/// <summary>Port that puts windows a Rex Wall sync moved back into the sessions they came from, over the <c lang="text">rex</c> CLI (issue 5537).</summary>
public interface IRexWallRestore
{
    /// <summary>Moves each block back to its original session; a block that can't move is reported, never skipped silently.</summary>
    /// <param name="moves">The recorded moves to undo, read from the board's <c lang="text">rex.wall.synced</c> events.</param>
    /// <param name="cancellationToken">Cancels the restore.</param>
    /// <returns>What came back and what did not, or an error when Rex is not available (<c lang="text">SND-BOARD-005</c>).</returns>
    public ValueTask<Result<RexWallRestoreOutcome>> Restore(IReadOnlyList<RexWallMove> moves, CancellationToken cancellationToken);
}
