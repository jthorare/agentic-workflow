using Aw.Sindri.Features.Scrub;
using Aw.Sindri.Tests.Workflow.Effects;

namespace Aw.Sindri.Tests.Scrub;

/// <summary>'sindri scrub --staged' still finds a staged secret when the diff has a '+++ ' content line (issue 5126) or the git config changes the diff's path prefixes (issue 5123).</summary>
public sealed class ScrubStagedDiffShapeTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact, Trait("Lane", "integration")]
    public async Task Staged_during_a_merge_refuses_a_secret_added_after_a_content_line_that_reads_like_a_file_header()
    {
        using var repo = await TempGitRepo.Create();
        await CommitFile(repo, "f.txt", "a\n", "base");
        _ = await repo.Git("checkout", "-q", "-b", "other");
        await CommitFile(repo, "f.txt", "a\n++ b/g.txt\n", "header-like line");
        _ = await repo.Git("checkout", "-q", "main");
        _ = await repo.Git("-c", "user.email=t@example.invalid", "-c", "user.name=t", "merge", "--no-commit", "--no-ff", "other");
        await File.WriteAllTextAsync(Path.Combine(repo.Path, "f.txt"), $"a\n++ b/g.txt\nk = \"{ScrubFixtures.Secret}\"\n", Token);
        _ = await repo.Git("add", "f.txt");

        var done = await ScrubRig.Service().Handle(new ScrubRequest(ScrubMode.Staged, Repo: repo.Path), Token);

        Assert.True(done.IsError, "the scrub passed a staged secret");
        Assert.Equal("SND-SCRUB-002", done.Error.Code);
        Assert.Contains("f.txt:3", done.Error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(ScrubFixtures.Secret, done.Error.Message, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "integration")]
    public async Task Staged_refuses_a_secret_added_after_a_content_line_that_reads_like_a_file_header()
    {
        using var repo = await TempGitRepo.Create();
        await File.WriteAllTextAsync(Path.Combine(repo.Path, "n.txt"), $"++ x\nk = \"{ScrubFixtures.Secret}\"\n", Token);
        _ = await repo.Git("add", "n.txt");

        var done = await ScrubRig.Service().Handle(new ScrubRequest(ScrubMode.Staged, Repo: repo.Path), Token);

        Assert.True(done.IsError, "the scrub passed a staged secret");
        Assert.Equal("SND-SCRUB-002", done.Error.Code);
        Assert.Contains("n.txt:2", done.Error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(ScrubFixtures.Secret, done.Error.Message, StringComparison.Ordinal);
    }

    [Theory, Trait("Lane", "integration")]
    [InlineData("diff.mnemonicPrefix")]
    [InlineData("diff.noprefix")]
    public async Task Staged_refuses_an_added_secret_when_the_repo_config_changes_the_diff_prefixes(string key)
    {
        using var repo = await TempGitRepo.Create();
        _ = await repo.Git("config", key, "true");
        await File.WriteAllTextAsync(Path.Combine(repo.Path, "f.txt"), $"k = \"{ScrubFixtures.Secret}\"\n", Token);
        _ = await repo.Git("add", "f.txt");

        var done = await ScrubRig.Service().Handle(new ScrubRequest(ScrubMode.Staged, Repo: repo.Path), Token);

        Assert.True(done.IsError, $"the scrub passed a staged secret under {key}=true");
        Assert.Equal("SND-SCRUB-002", done.Error.Code);
        Assert.Contains("f.txt:1", done.Error.Message, StringComparison.Ordinal);
    }

    private static async Task CommitFile(TempGitRepo repo, string name, string content, string message)
    {
        await File.WriteAllTextAsync(Path.Combine(repo.Path, name), content, Token);
        _ = await repo.Git("add", name);
        _ = await repo.Git("-c", "user.email=t@example.invalid", "-c", "user.name=t", "commit", "-q", "--no-verify", "-m", message);
    }
}
