using System.Security.Cryptography;
using Aw.Sindri.Core.FixProofs;

namespace Aw.Sindri.Tests.FixProofs;

/// <summary>What every <see cref="IProofBaselines"/> gives: the newest accepted picture of each screen, apart for each repository.</summary>
public abstract class ProofBaselinesContract
{
    private const string Repo = "acme/api";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    /// <summary>A store without pictures.</summary>
    /// <returns>The store.</returns>
    protected abstract IProofBaselines Create();

    /// <summary>A path for a copy, where nothing is yet.</summary>
    /// <returns>The folder.</returns>
    protected abstract string NewFolder();

    /// <summary>A second picture replaces the first, and the answer names the one it replaced.</summary>
    /// <returns>The test.</returns>
    [Fact]
    public async Task The_newest_accepted_picture_is_the_one_that_is_copied()
    {
        var store = Create();
        Assert.Null((await store.Accept(Repo, "home", Png(1), Token)).Value);
        Assert.Equal(Convert.ToHexStringLower(SHA256.HashData(Png(1))), (await store.Accept(Repo, "home", Png(2), Token)).Value);
        Assert.Null((await store.Accept(Repo, "menu", Png(3), Token)).Value);
        var folder = NewFolder();

        Assert.Equal(2, (await store.SnapshotForRepo(Repo, folder, Token)).Value);

        Assert.Equal(Png(2), await File.ReadAllBytesAsync(Path.Combine(folder, "home.png"), Token));
        Assert.Equal(Png(3), await File.ReadAllBytesAsync(Path.Combine(folder, "menu.png"), Token));
    }

    /// <summary>A repository never sees the pictures of another.</summary>
    /// <returns>The test.</returns>
    [Fact]
    public async Task Another_repository_gets_an_empty_folder()
    {
        var store = Create();
        Assert.True((await store.Accept(Repo, "home", Png(1), Token)).IsSuccess);
        var folder = NewFolder();

        Assert.Equal(0, (await store.SnapshotForRepo("acme/web", folder, Token)).Value);

        Assert.Empty(Directory.EnumerateFileSystemEntries(folder));
    }

    /// <summary>A name that can't name a file, and bytes that are no PNG, are refused and keep nothing.</summary>
    /// <param name="repo">The repository.</param>
    /// <param name="key">The screen.</param>
    /// <param name="isPng">Whether the bytes are a PNG.</param>
    /// <returns>The test.</returns>
    [Theory]
    [InlineData("acme", "home", true)]
    [InlineData("../acme", "home", true)]
    [InlineData(Repo, "../home", true)]
    [InlineData(Repo, "Home", true)]
    [InlineData(Repo, "home", false)]
    public async Task A_name_or_a_picture_that_can_not_be_kept_is_refused(string repo, string key, bool isPng)
    {
        var store = Create();

        Assert.Equal("SND-PROOF-013", (await store.Accept(repo, key, isPng ? Png(1) : [1, 2, 3], Token)).Error.Code);

        Assert.Equal(0, (await store.SnapshotForRepo(Repo, NewFolder(), Token)).Value);
    }

    private static byte[] Png(byte last) => [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, last];
}
