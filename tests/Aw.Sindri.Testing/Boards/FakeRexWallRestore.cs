using Aw.Kernel;
using Aw.Sindri.Core.Sessions;

namespace Aw.Sindri.Testing.Boards;

/// <summary>In-memory <see cref="IRexWallRestore"/> (issue 5537): knows which session each block is in, moves a block that is in its wall back home, and reports the rest.</summary>
public sealed class FakeRexWallRestore : IRexWallRestore
{
    private readonly Dictionary<string, string?> _where = new(StringComparer.Ordinal);
    private readonly List<string[]> _asked = [];

    /// <summary>Every restore asked for, as the block ids of its moves.</summary>
    public IReadOnlyList<string[]> Asked => _asked;

    /// <summary>Puts <paramref name="block"/> in <paramref name="session"/>; null closes it.</summary>
    /// <param name="block">The block id.</param>
    /// <param name="session">The session it is in now, or null when it is gone.</param>
    /// <returns>This fake.</returns>
    public FakeRexWallRestore With(string block, string? session)
    {
        _where[block] = session;
        return this;
    }

    /// <inheritdoc/>
    public ValueTask<Result<RexWallRestoreOutcome>> Restore(IReadOnlyList<RexWallMove> moves, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(moves);
        _asked.Add([.. moves.Select(static m => m.Block)]);
        var restored = new List<RexWallMove>();
        var failed = new List<RexWallRestoreFailure>();
        foreach (var move in moves)
        {
            var now = _where.TryGetValue(move.Block, out var session) ? session : move.WallSession;
            if (string.Equals(now, move.WallSession, StringComparison.Ordinal) || string.Equals(now, move.SourceSession, StringComparison.Ordinal))
            {
                _where[move.Block] = move.SourceSession;
                restored.Add(move);
            }
            else
            {
                failed.Add(new RexWallRestoreFailure(move, now is null ? "the block is gone" : $"the block is now in session {now}"));
            }
        }

        return ValueTask.FromResult<Result<RexWallRestoreOutcome>>(new RexWallRestoreOutcome(restored, failed));
    }
}
