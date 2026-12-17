using Aw.Kernel.Testing;
using Aw.Sindri.Infrastructure.Worktrees;
using Aw.Sindri.Tests.Ledger;

namespace Aw.Sindri.Tests.Worktrees;

/// <summary>The walk behind the background folder sizes (issue 5042), over a real folder.</summary>
[Lane(TestLane.Integration)]
public sealed class WorktreeSizeWalkTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static string Tree(TempHome home)
    {
        var tree = Path.Combine(home.Path, "tree");
        _ = Directory.CreateDirectory(Path.Combine(tree, ".git", "objects"));
        _ = Directory.CreateDirectory(Path.Combine(tree, "src"));
        File.WriteAllBytes(Path.Combine(tree, "a.txt"), new byte[3]);
        File.WriteAllBytes(Path.Combine(tree, ".git", "objects", "pack"), new byte[5]);
        File.WriteAllBytes(Path.Combine(tree, "src", ".hidden"), new byte[11]);
        return tree;
    }

    [Fact]
    public void It_sums_every_file_with_the_dot_folders_and_a_missing_folder_has_no_size()
    {
        using var home = new TempHome();

        Assert.Equal(19L, WorktreeSizeCache.Walk(Tree(home), Token));
        Assert.Null(WorktreeSizeCache.Walk(Path.Combine(home.Path, "nope"), Token));
    }

    [Fact]
    public void It_follows_no_link()
    {
        using var home = new TempHome();
        var tree = Tree(home);
        var outside = Path.Combine(home.Path, "outside");
        _ = Directory.CreateDirectory(outside);
        File.WriteAllBytes(Path.Combine(outside, "big"), new byte[100]);
        _ = Directory.CreateSymbolicLink(Path.Combine(tree, "linked"), outside);
        _ = File.CreateSymbolicLink(Path.Combine(tree, "linked-file"), Path.Combine(outside, "big"));

        Assert.Equal(19L, WorktreeSizeCache.Walk(tree, Token));
    }

    [Fact]
    public async Task It_stops_when_cancelled()
    {
        using var home = new TempHome();
        var tree = Tree(home);
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Token);
        await stop.CancelAsync();

        _ = Assert.ThrowsAny<OperationCanceledException>(() => WorktreeSizeCache.Walk(tree, stop.Token));
    }
}
