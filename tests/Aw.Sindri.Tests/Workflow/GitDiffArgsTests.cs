using Aw.Scrub;
using Aw.Sindri.Host.Scrub;
using Aw.Sindri.Tests.Scrub;
using Aw.Sindri.Infrastructure.Workflow;
using Aw.Sindri.Tests.Workflow.Effects;

namespace Aw.Sindri.Tests.Workflow;

/// <summary>The PR secret gate and the checks' branch changes read every added line whatever the repo's diff prefix config (issue 5123) and whatever header-like text a file holds (issue 5126).</summary>
public sealed class GitDiffArgsTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory, Trait("Lane", "integration")]
    [InlineData("diff.noprefix")]
    [InlineData("diff.mnemonicPrefix")]
    public async Task The_pr_secret_gate_reads_every_added_line_under_a_repo_diff_prefix_config(string key)
    {
        using var repo = await TempGitRepo.Create();
        var baseSha = await repo.Git("rev-parse", "HEAD");
        await CommitFile(repo, "f.txt", "a\n++ b/g.txt\nsecret\n");
        _ = await repo.Git("config", key, "true");

        var added = await new GitDiffContent(ScrubRig.Git).AddedLines(repo.Path, baseSha, "HEAD", Token);

        Assert.False(added.IsError);
        Assert.Equal([("f.txt", 1, "a"), ("f.txt", 2, "++ b/g.txt"), ("f.txt", 3, "secret")], added.Value);
    }

    [Theory, Trait("Lane", "integration")]
    [InlineData("diff.noprefix")]
    [InlineData("diff.mnemonicPrefix")]
    public async Task The_branch_changes_read_every_added_line_under_a_repo_diff_prefix_config(string key)
    {
        using var repo = await TempGitRepo.Create();
        var baseSha = await repo.Git("rev-parse", "HEAD");
        await CommitFile(repo, "f.txt", "a\n++ b/g.txt\nsecret\n");
        _ = await repo.Git("config", key, "true");
        var head = await repo.Git("rev-parse", "HEAD");

        var changes = await new GitBranchChangesAdapter(ScrubRig.Git).Between(repo.Path, baseSha, head, Token);

        Assert.False(changes.IsError);
        Assert.Equal(
            [("f.txt", 1, "a"), ("f.txt", 2, "++ b/g.txt"), ("f.txt", 3, "secret")],
            changes.Value.AddedLines.Select(static l => (l.Path, l.Line, l.Text)));
    }

    private static async Task CommitFile(TempGitRepo repo, string name, string content)
    {
        await File.WriteAllTextAsync(Path.Combine(repo.Path, name), content, Token);
        _ = await repo.Git("add", name);
        _ = await repo.Git("-c", "user.email=t@example.invalid", "-c", "user.name=t", "commit", "-q", "--no-verify", "-m", "add");
    }
}
