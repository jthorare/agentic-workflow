using Aw.Sindri.Core.Worktrees;

namespace Aw.Sindri.Tests.Worktrees;

/// <summary>The contract every <see cref="IBuildOutput"/> honours: it deletes build output that git ignores, and nothing else.</summary>
public abstract class BuildOutputContract
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    /// <summary>Makes the port and a worktree.</summary>
    /// <param name="built">Whether the worktree was built.</param>
    /// <param name="ignored">Whether its git ignores the build output.</param>
    /// <returns>The port and the worktree's folder.</returns>
    internal abstract (IBuildOutput Output, string Path) Create(bool built, bool ignored);

    [Fact]
    public async Task Ignored_build_output_is_deleted_once()
    {
        var (output, path) = Create(built: true, ignored: true);

        Assert.True(output.Has(path));
        Assert.True(await output.Delete(path, Token));
        Assert.False(output.Has(path));
        Assert.False(await output.Delete(path, Token));
    }

    [Fact]
    public async Task Output_that_git_does_not_ignore_stays()
    {
        var (output, path) = Create(built: true, ignored: false);

        Assert.False(await output.Delete(path, Token));
        Assert.True(output.Has(path));
    }

    [Fact]
    public async Task A_tree_that_was_never_built_has_none()
    {
        var (output, path) = Create(built: false, ignored: true);

        Assert.False(output.Has(path));
        Assert.False(await output.Delete(path, Token));
    }
}
