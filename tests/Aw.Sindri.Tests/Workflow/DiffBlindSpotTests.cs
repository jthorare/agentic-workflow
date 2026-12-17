using Aw.Sindri.Infrastructure.Setup;
using Aw.Sindri.Infrastructure.Workflow;
using Aw.Sindri.Tests.Workflow.Effects;

namespace Aw.Sindri.Tests.Workflow;

/// <summary>
/// The three readers of the zero-context diff (the PR secret gate, the checks' branch changes and 'sindri scrub --staged') read every added line of a file git calls binary, of a file whose name git
/// quotes, and of every file in the repo when 'diff.relative' is on and they run from a subfolder (issue 5190).
/// </summary>
public sealed class DiffBlindSpotTests
{
    private const string Attributes = "*.pem binary\nlock.txt -diff\n";

    // blob.dat has a NUL byte, so git sniffs it as binary; key.pem and lock.txt are binary or -diff by .gitattributes.
    private static readonly (string Path, int Line, string Text)[] _binaryLines =
        [("blob.dat", 1, "\0bin"), ("blob.dat", 2, "SECRET"), ("key.pem", 1, "SECRET"), ("lock.txt", 1, "SECRET")];

    private static readonly (string Path, int Line, string Text)[] _relativeLines = [("sub/s.txt", 1, "s"), ("top.txt", 1, "secret")];

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact, Trait("Lane", "integration")]
    public async Task The_pr_secret_gate_reads_the_added_lines_of_files_git_calls_binary()
    {
        using var repo = await TempGitRepo.Create();
        await Commit(repo, ".gitattributes", Attributes);
        var baseSha = await repo.Git("rev-parse", "HEAD");
        await WriteBinaryFiles(repo);
        await CommitStaged(repo);

        var added = await new GitDiffContent().AddedLines(repo.Path, baseSha, Token);

        Assert.False(added.IsError);
        Assert.Equal(_binaryLines, added.Value);
    }

    [Fact, Trait("Lane", "integration")]
    public async Task The_branch_changes_read_the_added_lines_of_files_git_calls_binary()
    {
        using var repo = await TempGitRepo.Create();
        await Commit(repo, ".gitattributes", Attributes);
        var baseSha = await repo.Git("rev-parse", "HEAD");
        await WriteBinaryFiles(repo);
        await CommitStaged(repo);
        var head = await repo.Git("rev-parse", "HEAD");

        var changes = await new GitBranchChanges().Between(repo.Path, baseSha, head, Token);

        Assert.False(changes.IsError);
        Assert.Equal(_binaryLines, changes.Value.AddedLines.Select(static l => (l.Path, l.Line, l.Text)));
    }

    [Fact, Trait("Lane", "integration")]
    public async Task Staged_reads_the_added_lines_of_files_git_calls_binary()
    {
        using var repo = await TempGitRepo.Create();
        await Commit(repo, ".gitattributes", Attributes);
        await WriteBinaryFiles(repo);

        var staged = await new GitPreCommit().StagedAddedLines(repo.Path, Token);

        Assert.False(staged.IsError);
        Assert.Equal(_binaryLines, staged.Value.Select(static l => (l.Path, l.Line, l.Text)));
    }

    [Fact, Trait("Lane", "integration")]
    public async Task The_pr_secret_gate_reads_the_added_lines_of_a_file_whose_name_git_quotes()
    {
        using var repo = await TempGitRepo.Create();
        var baseSha = await repo.Git("rev-parse", "HEAD");
        await Commit(repo, "q\"x.txt", "secret\n");

        var added = await new GitDiffContent().AddedLines(repo.Path, baseSha, Token);

        Assert.False(added.IsError);
        Assert.Equal([("q\"x.txt", 1, "secret")], added.Value);
    }

    [Fact, Trait("Lane", "integration")]
    public async Task The_branch_changes_read_the_added_lines_of_a_file_whose_name_git_quotes()
    {
        using var repo = await TempGitRepo.Create();
        var baseSha = await repo.Git("rev-parse", "HEAD");
        await Commit(repo, "q\"x.txt", "secret\n");
        var head = await repo.Git("rev-parse", "HEAD");

        var changes = await new GitBranchChanges().Between(repo.Path, baseSha, head, Token);

        Assert.False(changes.IsError);
        Assert.Equal([("q\"x.txt", 1, "secret")], changes.Value.AddedLines.Select(static l => (l.Path, l.Line, l.Text)));
    }

    [Fact, Trait("Lane", "integration")]
    public async Task Staged_reads_the_added_lines_of_a_file_whose_name_git_quotes()
    {
        using var repo = await TempGitRepo.Create();
        await File.WriteAllTextAsync(Path.Combine(repo.Path, "q\"x.txt"), "secret\n", Token);
        _ = await repo.Git("add", "q\"x.txt");

        var staged = await new GitPreCommit().StagedAddedLines(repo.Path, Token);

        Assert.False(staged.IsError);
        Assert.Equal([("q\"x.txt", 1, "secret")], staged.Value.Select(static l => (l.Path, l.Line, l.Text)));
    }

    [Fact, Trait("Lane", "integration")]
    public async Task The_pr_secret_gate_run_from_a_subfolder_reads_the_whole_repo_under_diff_relative()
    {
        using var repo = await TempGitRepo.Create();
        await Commit(repo, "sub/keep.txt", "keep\n");
        var baseSha = await repo.Git("rev-parse", "HEAD");
        await WriteRelativeFiles(repo);
        await CommitStaged(repo);
        _ = await repo.Git("config", "diff.relative", "true");

        var added = await new GitDiffContent().AddedLines(Path.Combine(repo.Path, "sub"), baseSha, Token);

        Assert.False(added.IsError);
        Assert.Equal(_relativeLines, added.Value);
    }

    [Fact, Trait("Lane", "integration")]
    public async Task The_branch_changes_run_from_a_subfolder_read_the_whole_repo_under_diff_relative()
    {
        using var repo = await TempGitRepo.Create();
        await Commit(repo, "sub/keep.txt", "keep\n");
        var baseSha = await repo.Git("rev-parse", "HEAD");
        await WriteRelativeFiles(repo);
        await CommitStaged(repo);
        var head = await repo.Git("rev-parse", "HEAD");
        _ = await repo.Git("config", "diff.relative", "true");

        var changes = await new GitBranchChanges().Between(Path.Combine(repo.Path, "sub"), baseSha, head, Token);

        Assert.False(changes.IsError);
        Assert.Equal(_relativeLines, changes.Value.AddedLines.Select(static l => (l.Path, l.Line, l.Text)));
    }

    [Fact, Trait("Lane", "integration")]
    public async Task Staged_run_from_a_subfolder_reads_the_whole_repo_under_diff_relative()
    {
        using var repo = await TempGitRepo.Create();
        await Commit(repo, "sub/keep.txt", "keep\n");
        await WriteRelativeFiles(repo);
        _ = await repo.Git("config", "diff.relative", "true");

        var staged = await new GitPreCommit().StagedAddedLines(Path.Combine(repo.Path, "sub"), Token);

        Assert.False(staged.IsError);
        Assert.Equal(_relativeLines, staged.Value.Select(static l => (l.Path, l.Line, l.Text)));
    }

    // Writes and stages the three binary files.
    private static async Task WriteBinaryFiles(TempGitRepo repo)
    {
        await File.WriteAllTextAsync(Path.Combine(repo.Path, "blob.dat"), "\0bin\nSECRET\n", Token);
        await File.WriteAllTextAsync(Path.Combine(repo.Path, "key.pem"), "SECRET\n", Token);
        await File.WriteAllTextAsync(Path.Combine(repo.Path, "lock.txt"), "SECRET\n", Token);
        _ = await repo.Git("add", "blob.dat", "key.pem", "lock.txt");
    }

    // Writes and stages one file inside 'sub/' and one at the repo root.
    private static async Task WriteRelativeFiles(TempGitRepo repo)
    {
        await File.WriteAllTextAsync(Path.Combine(repo.Path, "sub", "s.txt"), "s\n", Token);
        await File.WriteAllTextAsync(Path.Combine(repo.Path, "top.txt"), "secret\n", Token);
        _ = await repo.Git("add", "sub/s.txt", "top.txt");
    }

    private static async Task Commit(TempGitRepo repo, string name, string content)
    {
        var path = Path.Combine(repo.Path, name);
        _ = Directory.CreateDirectory(Path.GetDirectoryName(path)!);   // why: the path is always inside the repo
        await File.WriteAllTextAsync(path, content, Token);
        _ = await repo.Git("add", name);
        await CommitStaged(repo);
    }

    private static async Task CommitStaged(TempGitRepo repo) =>
        _ = await repo.Git("-c", "user.email=t@example.invalid", "-c", "user.name=t", "commit", "-q", "--no-verify", "-m", "add");
}
