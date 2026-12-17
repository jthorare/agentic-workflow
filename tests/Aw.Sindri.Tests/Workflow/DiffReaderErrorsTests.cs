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

    private static Task Commit(string directory) =>
        TempGitRepo.GitIn(directory, "-c", "user.email=t@example.invalid", "-c", "user.name=t", "commit", "-q", "--no-verify", "-m", "change");
}
