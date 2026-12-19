using Aw.Kernel.Testing;
using Aw.Sindri.Infrastructure.Worktrees;
using Aw.Sindri.Tests.Workflow.Effects;

namespace Aw.Sindri.Tests.Worktrees;

/// <summary>The collision radar's git reads (#5511 PR 4) against a real temp repo: the committed diff against the base, the working tree on top of it, and a stamp that moves with a commit.</summary>
[Lane(TestLane.Integration)]
public sealed class GitWorktreeChangesTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Changed_joins_the_diff_against_the_base_with_modified_and_untracked_files()
    {
        using var repo = await TempGitRepo.Create(2);
        var start = (await repo.Git("rev-parse", "HEAD~1")).Trim();
        var committed = (await repo.Git("diff", "--name-only", "HEAD~1", "HEAD")).Split('\n', StringSplitOptions.RemoveEmptyEntries);
        _ = Directory.CreateDirectory(Path.Combine(repo.Path, "infra", "prod"));
        await File.WriteAllTextAsync(Path.Combine(repo.Path, "infra", "prod", "main.tf"), "x", Ct);

        var changed = await new GitWorktreeChanges().Changed(repo.Path, start, Ct);

        Assert.True(changed.IsSuccess, changed.IsError ? changed.Error.Message : null);
        Assert.Equal([.. committed.Append("infra/prod/main.tf").Order(StringComparer.Ordinal)], changed.Value);
    }

    [Fact]
    public async Task Changed_fails_for_a_base_git_does_not_know()
    {
        using var repo = await TempGitRepo.Create();

        var changed = await new GitWorktreeChanges().Changed(repo.Path, new string('a', 40), Ct);

        Assert.True(changed.IsError);
    }

    [Fact]
    public async Task The_stamp_moves_with_a_commit_and_a_folder_git_cannot_read_has_none()
    {
        using var repo = await TempGitRepo.Create();
        var changes = new GitWorktreeChanges();
        var before = await changes.Fingerprint(repo.Path, Ct);

        await TempGitRepo.GitIn(repo.Path, "-c", "user.email=test@example.invalid", "-c", "user.name=test", "commit", "-q", "--allow-empty", "-m", "more");

        Assert.NotNull(before);
        Assert.NotEqual(before, await changes.Fingerprint(repo.Path, Ct), StringComparer.Ordinal);
        Assert.Null(await changes.Fingerprint(Path.Combine(Path.GetTempPath(), "aw-no-such-" + Path.GetRandomFileName()), Ct));
    }
}
