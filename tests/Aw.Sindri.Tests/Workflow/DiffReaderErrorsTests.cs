using Aw.Sindri.Infrastructure.Setup;
using Aw.Sindri.Infrastructure.Workflow;
using Aw.Sindri.Tests.Workflow.Effects;

namespace Aw.Sindri.Tests.Workflow;

/// <summary>What the readers of the diff answer when git fails or prints a diff the parser can't read: an error that says what broke, never a shorter list of lines.</summary>
public sealed class DiffReaderErrorsTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    // With the file's blob gone, git still lists the changed names but can't print the patch.
    [Fact, Trait("Lane", "integration")]
    public async Task The_branch_changes_name_the_patch_call_when_only_the_patch_fails()
    {
        using var repo = await TempGitRepo.Create();
        var baseSha = await repo.Git("rev-parse", "HEAD");
        await File.WriteAllTextAsync(Path.Combine(repo.Path, "f.txt"), "one\n", Token);
        _ = await repo.Git("add", "f.txt");
        await Commit(repo.Path);
        var head = await repo.Git("rev-parse", "HEAD");
        var blob = await repo.Git("rev-parse", "HEAD:f.txt");
        File.Delete(Path.Combine(repo.Path, ".git", "objects", blob[..2], blob[2..]));

        var changes = await new GitBranchChanges().Between(repo.Path, baseSha, head, Token);

        Assert.True(changes.IsError);
        Assert.Equal("SND-WF-015", changes.Error.Code);
        Assert.StartsWith("git diff --unified=0 failed in ", changes.Error.Message, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "integration")]
    public async Task The_branch_changes_name_the_file_list_call_when_it_fails()
    {
        using var repo = await TempGitRepo.Create();
        var head = await repo.Git("rev-parse", "HEAD");

        var changes = await new GitBranchChanges().Between(repo.Path, "0123456789012345678901234567890123456789", head, Token);

        Assert.True(changes.IsError);
        Assert.Equal("SND-WF-015", changes.Error.Code);
        Assert.StartsWith("git diff --name-status failed in ", changes.Error.Message, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "integration")]
    public async Task Staged_answers_SND_SCRUB_005_for_a_diff_the_parser_can_not_read()
    {
        using var repo = await RepoWithUnreadableBump();

        var staged = await new GitPreCommit().StagedAddedLines(repo.Path, Token);

        Assert.True(staged.IsError, "the staged scan read a diff the parser can't read");
        Assert.Equal("SND-SCRUB-005", staged.Error.Code);
        Assert.Contains("added line outside every hunk", staged.Error.Message, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "integration")]
    public async Task The_pr_secret_gate_answers_SND_WF_015_for_a_diff_the_parser_can_not_read()
    {
        using var repo = await RepoWithUnreadableBump();
        var baseSha = await repo.Git("rev-parse", "HEAD");
        await Commit(repo.Path);

        var added = await new GitDiffContent().AddedLines(repo.Path, baseSha, Token);

        Assert.True(added.IsError, "the gate read a diff the parser can't read");
        Assert.Equal("SND-WF-015", added.Error.Code);
        Assert.Contains("added line outside every hunk", added.Error.Message, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "integration")]
    public async Task The_branch_changes_answer_SND_WF_015_for_a_diff_the_parser_can_not_read()
    {
        using var repo = await RepoWithUnreadableBump();
        var baseSha = await repo.Git("rev-parse", "HEAD");
        await Commit(repo.Path);
        var head = await repo.Git("rev-parse", "HEAD");

        var changes = await new GitBranchChanges().Between(repo.Path, baseSha, head, Token);

        Assert.True(changes.IsError, "the branch changes read a diff the parser can't read");
        Assert.Equal("SND-WF-015", changes.Error.Code);
        Assert.Contains("added line outside every hunk", changes.Error.Message, StringComparison.Ordinal);
    }

    // A repo with a staged bump of the submodule 'sub'. Git prints the bump with the submodule's own external diff, which '--no-ext-diff' doesn't reach, and that one prints a '+' line with no header and no hunk.
    private static async Task<TempGitRepo> RepoWithUnreadableBump()
    {
        var repo = await TempGitRepo.Create();
        _ = await repo.Git("config", "diff.submodule", "diff");
        var sub = Path.Combine(repo.Path, "sub");
        _ = Directory.CreateDirectory(sub);
        await TempGitRepo.GitIn(sub, "init", "-q", "-b", "main");
        await TempGitRepo.GitIn(sub, "config", "diff.external", "echo +x");
        await CommitSubmodule(repo, sub, "a\n");
        await Commit(repo.Path);
        await CommitSubmodule(repo, sub, "b\n");
        return repo;
    }

    // Commits the submodule's one file with this content and stages the new submodule commit in the repo.
    private static async Task CommitSubmodule(TempGitRepo repo, string sub, string content)
    {
        await File.WriteAllTextAsync(Path.Combine(sub, "f.txt"), content, Token);
        await TempGitRepo.GitIn(sub, "add", "f.txt");
        await Commit(sub);
        _ = await repo.Git("add", "sub");
    }

    private static Task Commit(string directory) =>
        TempGitRepo.GitIn(directory, "-c", "user.email=t@example.invalid", "-c", "user.name=t", "commit", "-q", "--no-verify", "-m", "change");
}
