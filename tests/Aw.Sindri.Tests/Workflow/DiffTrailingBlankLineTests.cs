using Aw.Sindri.Infrastructure.Setup;
using Aw.Sindri.Infrastructure.Workflow;
using Aw.Sindri.Tests.Workflow.Effects;

namespace Aw.Sindri.Tests.Workflow;

/// <summary>
/// The three readers of the diff read one that ends with a blank context line (issue 5282). With 'diff.submodule=diff' git prints a submodule bump with context lines, whatever '--unified=0' says, so a file that
/// ends with a blank line ends the diff with a line of one space.
/// </summary>
public sealed class DiffTrailingBlankLineTests
{
    private static readonly (string Path, int Line, string Text)[] _bumpLines = [("sub/f.txt", 2, "B")];

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact, Trait("Lane", "integration")]
    public async Task Staged_reads_a_submodule_bump_whose_diff_ends_with_a_blank_line()
    {
        using var repo = await RepoWithSubmodule();
        await StageBump(repo);

        var staged = await new GitPreCommit().StagedAddedLines(repo.Path, Token);

        Assert.False(staged.IsError, staged.IsError ? staged.Error.Message : null);
        Assert.Equal(_bumpLines, staged.Value.Select(static l => (l.Path, l.Line, l.Text)));
    }

    [Fact, Trait("Lane", "integration")]
    public async Task The_pr_secret_gate_reads_a_submodule_bump_whose_diff_ends_with_a_blank_line()
    {
        using var repo = await RepoWithSubmodule();
        var baseSha = await repo.Git("rev-parse", "HEAD");
        await StageBump(repo);
        await Commit(repo.Path);

        var added = await new GitDiffContent().AddedLines(repo.Path, baseSha, Token);

        Assert.False(added.IsError, added.IsError ? added.Error.Message : null);
        Assert.Equal(_bumpLines, added.Value);
    }

    [Fact, Trait("Lane", "integration")]
    public async Task The_branch_changes_read_a_submodule_bump_whose_diff_ends_with_a_blank_line()
    {
        using var repo = await RepoWithSubmodule();
        var baseSha = await repo.Git("rev-parse", "HEAD");
        await StageBump(repo);
        await Commit(repo.Path);
        var head = await repo.Git("rev-parse", "HEAD");

        var changes = await new GitBranchChanges().Between(repo.Path, baseSha, head, Token);

        Assert.False(changes.IsError, changes.IsError ? changes.Error.Message : null);
        Assert.Equal(_bumpLines, changes.Value.AddedLines.Select(static l => (l.Path, l.Line, l.Text)));
    }

    // A repo that holds the submodule 'sub', whose one file ends with a blank line, and that prints a submodule's change as a diff.
    private static async Task<TempGitRepo> RepoWithSubmodule()
    {
        var repo = await TempGitRepo.Create();
        _ = await repo.Git("config", "diff.submodule", "diff");
        var sub = Path.Combine(repo.Path, "sub");
        _ = Directory.CreateDirectory(sub);
        await TempGitRepo.GitIn(sub, "init", "-q", "-b", "main");
        await File.WriteAllTextAsync(Path.Combine(sub, "f.txt"), "a\nb\nc\n\n", Token);
        await TempGitRepo.GitIn(sub, "add", "f.txt");
        await Commit(sub);
        _ = await repo.Git("add", "sub");
        await Commit(repo.Path);
        return repo;
    }

    // Changes line 2 of the submodule's file, commits it there and stages the bump.
    private static async Task StageBump(TempGitRepo repo)
    {
        var sub = Path.Combine(repo.Path, "sub");
        await File.WriteAllTextAsync(Path.Combine(sub, "f.txt"), "a\nB\nc\n\n", Token);
        await TempGitRepo.GitIn(sub, "add", "f.txt");
        await Commit(sub);
        _ = await repo.Git("add", "sub");
    }

    private static Task Commit(string directory) =>
        TempGitRepo.GitIn(directory, "-c", "user.email=t@example.invalid", "-c", "user.name=t", "commit", "-q", "--no-verify", "-m", "change");
}
