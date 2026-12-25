using Aw.Sindri.Core.PublicText;
using Aw.Sindri.Infrastructure.PublicText;

namespace Aw.Sindri.Tests.PublicCheck;

public sealed class PublicSourcesTests : IDisposable
{
    private readonly PublicCheckWorld _world = new();

    public void Dispose() => _world.Dispose();

    private async Task<PublicCorpus> Corpus() => (await new GitPublicRepository().Main(_world.Clone, TestContext.Current.CancellationToken)).Value;

    private IReadOnlyList<PublicFinding> Words(PublicCorpus corpus, string text) =>
        PublicTextRules.Check([new PublicLine("page.md", 1, text, PublicTextKind.Docs)], corpus, names: null, static _ => false);

    [Fact, Trait("Lane", "integration")]
    public async Task The_words_of_the_public_remotes_main_are_published()
    {
        _world.Publish("docs/words.md", "frobnicator");

        Assert.Empty(Words(await Corpus(), "frobnicator"));
    }

    [Fact, Trait("Lane", "integration")]
    public async Task Neither_another_remotes_main_nor_the_local_main_publishes_a_word()
    {
        _world.Publish("docs/words.md", "frobnicator");
        PublicCheckWorld.Write(_world.Clone, "private.md", "xylograph");
        _ = PublicCheckWorld.Git(_world.Clone, "add", "-A");
        _ = PublicCheckWorld.Git(_world.Clone, "commit", "-q", "-m", "docs: not sent");
        _ = PublicCheckWorld.Git(_world.Clone, "remote", "rename", "origin", "public");
        _ = PublicCheckWorld.Git(_world.Clone, "remote", "add", "origin", "https://github.com/quibbleco/gizmoworks-app.git");
        _ = PublicCheckWorld.Git(_world.Clone, "update-ref", "refs/remotes/origin/main", "HEAD");

        var corpus = await Corpus();

        Assert.Empty(Words(corpus, "frobnicator"));
        Assert.Single(Words(corpus, "xylograph"));
    }

    [Fact, Trait("Lane", "integration")]
    public async Task A_clone_without_the_public_remotes_main_is_an_error()
    {
        _ = PublicCheckWorld.Git(_world.Clone, "commit", "-q", "--allow-empty", "-m", "docs: not sent");

        var read = await new GitPublicRepository().Main(_world.Clone, TestContext.Current.CancellationToken);

        Assert.Equal("SND-PUBLIC-001", read.Error.Code);
    }

    [Fact, Trait("Lane", "integration")]
    public async Task A_clone_of_another_repo_is_an_error() =>
        Assert.True((await new GitPublicRepository().Main(_world.Work, TestContext.Current.CancellationToken)).IsError);

    [Fact, Trait("Lane", "integration")]
    public async Task A_write_into_a_git_repo_or_a_full_folder_is_refused()
    {
        var files = new Dictionary<string, string>(StringComparer.Ordinal) { ["a/b.md"] = "board" };
        var folder = Path.Combine(_world.Root, "out");

        Assert.True((await new PublicFiles().Write(Path.Combine(_world.Clone, "out"), files, TestContext.Current.CancellationToken)).IsError);
        Assert.False((await new PublicFiles().Write(folder, files, TestContext.Current.CancellationToken)).IsError);
        Assert.True((await new PublicFiles().Write(folder, files, TestContext.Current.CancellationToken)).IsError);
        Assert.Equal("board", (await new PublicFiles().Read(folder, TestContext.Current.CancellationToken)).Value["a/b.md"]);
    }

    [Fact, Trait("Lane", "integration")]
    public async Task A_file_that_is_not_text_is_an_error()
    {
        var path = Path.Combine(_world.Root, "blob.bin");
        await File.WriteAllBytesAsync(path, [0, 1, 2], TestContext.Current.CancellationToken);

        Assert.True((await new PublicFiles().Read(path, TestContext.Current.CancellationToken)).IsError);
    }
}
