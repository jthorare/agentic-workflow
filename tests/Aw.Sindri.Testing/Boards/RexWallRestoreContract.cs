using Aw.Sindri.Core.Sessions;
using Xunit;

namespace Aw.Sindri.Testing.Boards;

/// <summary>The contract every <see cref="IRexWallRestore"/> honours (issue 5537), run against <see cref="FakeRexWallRestore"/> and the `rex` CLI adapter over a scripted `rex`.</summary>
public abstract class RexWallRestoreContract
{
    /// <summary>The move every case undoes: block <c lang="text">blk-1</c> left <c lang="text">sess-a</c> for <c lang="text">sess-wall</c>.</summary>
    protected static readonly RexWallMove Move = new("blk-1", "sess-a", "win-old", "sess-wall");

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    /// <summary>A restore over a Rex where <see cref="Move"/>'s block sits alone in a window of <paramref name="blockSession"/>.</summary>
    /// <param name="blockSession">The session the block is in now; null when the block is gone.</param>
    /// <returns>The restore.</returns>
    protected abstract IRexWallRestore Create(string? blockSession);

    /// <summary>A block still in the wall goes back to its original session.</summary>
    /// <returns>The test.</returns>
    [Fact]
    public async Task A_block_in_the_wall_goes_home()
    {
        var outcome = (await Create("sess-wall").Restore([Move], Token)).Value;

        Expect.Sequence([Move], outcome.Restored);
        Expect.Equal(0, outcome.Failed.Count);
    }

    /// <summary>A block already back in its original session counts as restored.</summary>
    /// <returns>The test.</returns>
    [Fact]
    public async Task A_block_already_home_counts_as_restored()
    {
        var outcome = (await Create("sess-a").Restore([Move], Token)).Value;

        Expect.Sequence([Move], outcome.Restored);
    }

    /// <summary>A closed block, or one the person moved to a third session, is reported and not restored.</summary>
    /// <returns>The test.</returns>
    [Fact]
    public async Task A_gone_or_elsewhere_block_is_reported_not_restored()
    {
        var gone = (await Create(blockSession: null).Restore([Move], Token)).Value;
        var elsewhere = (await Create("sess-other").Restore([Move], Token)).Value;

        Expect.Equal((0, 0), (gone.Restored.Count, elsewhere.Restored.Count));
        Expect.Equal(Move, Expect.Only(gone.Failed).Move);
        Expect.Equal(Move, Expect.Only(elsewhere.Failed).Move);
    }
}
