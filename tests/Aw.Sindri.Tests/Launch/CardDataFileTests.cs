using Aw.Kernel.Testing;
using Aw.Sindri.Infrastructure.Launch;

namespace Aw.Sindri.Tests.Launch;

/// <summary>The file beside a column's skill line that holds the card's title and notes (issue 6782).</summary>
[Lane(TestLane.Integration)]
[System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
public sealed class CardDataFileTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("aw-card-data-").FullName;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private string Worktree()
    {
        var path = Path.Combine(_root, "worktree");
        _ = Directory.CreateDirectory(path);
        File.WriteAllText(Path.Combine(path, ".git"), "gitdir: elsewhere\n");
        return path;
    }

    [Fact]
    public async Task The_card_file_is_written_new_over_a_link_that_lies_there()
    {
        var worktree = Worktree();
        var other = Path.Combine(_root, "other.txt");
        await File.WriteAllTextAsync(other, "untouched", Token);
        var path = Path.Combine(worktree, CardDataFile.Name);
        _ = File.CreateSymbolicLink(path, other);

        var refused = await CardDataFile.Write(worktree, "the card", Token);

        Assert.Null(refused);
        Assert.Equal("untouched", await File.ReadAllTextAsync(other, Token));
        Assert.Null(new FileInfo(path).LinkTarget);
        Assert.Equal("the card\n", await File.ReadAllTextAsync(path, Token));
    }

    [Fact]
    public async Task Nothing_is_written_into_a_folder_that_is_a_link_or_no_worktree()
    {
        var worktree = Worktree();
        var link = Path.Combine(_root, "link");
        _ = Directory.CreateSymbolicLink(link, worktree);

        var linked = await CardDataFile.Write(link, "the card", Token);
        var plain = await CardDataFile.Write(_root, "the card", Token);

        Assert.NotNull(linked);
        Assert.NotNull(plain);
        Assert.False(File.Exists(Path.Combine(worktree, CardDataFile.Name)));
        Assert.False(File.Exists(Path.Combine(_root, CardDataFile.Name)));
    }
}
