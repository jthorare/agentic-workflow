using Aw.Sindri.Core.Checks;
using Aw.Sindri.Infrastructure.Workflow;
using Aw.Sindri.Tests.Workflow.Effects;

namespace Aw.Sindri.Tests.Workflow;

/// <summary>The branch's file list names each file as it is on disk, also when git would quote the name in its line output (issue 5230).</summary>
public sealed class GitBranchChangesFileNamesTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory, Trait("Lane", "integration")]
    [InlineData("q\"x.txt")]
    [InlineData("back\\slash.txt")]
    [InlineData("tab\tname.txt")]
    [InlineData("new\nline.txt")]
    public async Task The_file_list_holds_the_real_name_of_a_file_whose_name_git_quotes(string name)
    {
        using var repo = await TempGitRepo.Create();
        var baseSha = await repo.Git("rev-parse", "HEAD");
        await File.WriteAllTextAsync(Path.Combine(repo.Path, name), "one\n", Token);
        var added = await CommitAll(repo);
        await File.WriteAllTextAsync(Path.Combine(repo.Path, name), "two\n", Token);
        var modified = await CommitAll(repo);
        File.Delete(Path.Combine(repo.Path, name));
        var deleted = await CommitAll(repo);

        Assert.Equal([new ChangedFile(name, ChangeKind.Added)], await Files(repo, baseSha, added));
        Assert.Equal([new ChangedFile(name, ChangeKind.Modified)], await Files(repo, added, modified));
        Assert.Equal([new ChangedFile(name, ChangeKind.Deleted)], await Files(repo, modified, deleted));
    }

    [Fact, Trait("Lane", "integration")]
    public async Task The_file_list_holds_every_file_with_its_own_kind_in_path_order()
    {
        using var repo = await TempGitRepo.Create();
        await File.WriteAllTextAsync(Path.Combine(repo.Path, "b.txt"), "b\n", Token);
        await File.WriteAllTextAsync(Path.Combine(repo.Path, "c.txt"), "c\n", Token);
        var baseSha = await CommitAll(repo);
        await File.WriteAllTextAsync(Path.Combine(repo.Path, "a.txt"), "a\n", Token);
        await File.WriteAllTextAsync(Path.Combine(repo.Path, "b.txt"), "b2\n", Token);
        File.Delete(Path.Combine(repo.Path, "c.txt"));
        var head = await CommitAll(repo);

        Assert.Equal(
            [new ChangedFile("a.txt", ChangeKind.Added), new ChangedFile("b.txt", ChangeKind.Modified), new ChangedFile("c.txt", ChangeKind.Deleted)],
            await Files(repo, baseSha, head));
    }

    private static async Task<IReadOnlyList<ChangedFile>> Files(TempGitRepo repo, string from, string to)
    {
        var changes = await new GitBranchChanges().Between(repo.Path, from, to, Token);
        Assert.False(changes.IsError);
        return changes.Value.Files;
    }

    private static async Task<string> CommitAll(TempGitRepo repo)
    {
        _ = await repo.Git("add", "--all");
        _ = await repo.Git("-c", "user.email=t@example.invalid", "-c", "user.name=t", "commit", "-q", "--no-verify", "-m", "change");
        return await repo.Git("rev-parse", "HEAD");
    }
}
