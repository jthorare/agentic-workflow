using Aw.Scrub;
using Aw.Sindri.Host.Scrub;
using Aw.Sindri.Tests.Scrub;
using Aw.Sindri.Core.Checks;
using Aw.Sindri.Infrastructure.Setup;
using Aw.Sindri.Infrastructure.Workflow;
using Aw.Sindri.Tests.Workflow.Effects;

namespace Aw.Sindri.Tests.Workflow;

/// <summary>
/// The three readers of the zero-context diff (the PR secret gate, the checks' branch changes and 'sindri scrub --staged') read every added line of a file git calls binary, of a file whose name git
/// quotes, and of every file in the repo when 'diff.relative' is on and they run from a subfolder (issue 5190), and of a hunk the repo's config would fuse with its neighbour (PR 5235 review).
/// </summary>
public sealed class DiffBlindSpotTests
{
    private const string Attributes = "*.pem binary\nlock.txt -diff\n";

    // blob.dat has a NUL byte, so git sniffs it as binary; key.pem and lock.txt are binary or -diff by .gitattributes.
    private static readonly (string Path, int Line, string Text)[] _binaryLines =
        [("blob.dat", 1, "\0bin"), ("blob.dat", 2, "SECRET"), ("key.pem", 1, "SECRET"), ("lock.txt", 1, "SECRET")];

    // With diff.interHunkContext=3 git fuses the hunks of lines 2 and 4 into one, and with diff.suppressBlankEmpty=true it prints the blank line 3 between them as an empty line.
    private const string FusedBase = "a\nb\n\nc\nd\n";

    private static readonly (string Path, int Line, string Text)[] _fusedLines = [("f.txt", 2, "B1"), ("f.txt", 4, "MADEUP")];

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

        var added = await new GitDiffContent(ScrubRig.Git).AddedLines(repo.Path, baseSha, "HEAD", Token);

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

        var changes = await new GitBranchChangesAdapter(ScrubRig.Git).Between(repo.Path, baseSha, head, Token);

        Assert.False(changes.IsError);
        Assert.Equal(_binaryLines, changes.Value.AddedLines.Select(static l => (l.Path, l.Line, l.Text)));
    }

    [Fact, Trait("Lane", "integration")]
    public async Task Staged_reads_the_added_lines_of_files_git_calls_binary()
    {
        using var repo = await TempGitRepo.Create();
        await Commit(repo, ".gitattributes", Attributes);
        await WriteBinaryFiles(repo);

        var staged = await new GitPreCommit(ScrubRig.Git).StagedAddedLines(repo.Path, Token);

        Assert.False(staged.IsError);
        Assert.Equal(_binaryLines, staged.Value.Select(static l => (l.Path, l.Line, l.Text)));
    }

    [Fact, Trait("Lane", "integration")]
    public async Task The_pr_secret_gate_reads_the_added_lines_of_a_file_whose_name_git_quotes()
    {
        using var repo = await TempGitRepo.Create();
        var baseSha = await repo.Git("rev-parse", "HEAD");
        await Commit(repo, "q\"x.txt", "secret\n");

        var added = await new GitDiffContent(ScrubRig.Git).AddedLines(repo.Path, baseSha, "HEAD", Token);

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

        var changes = await new GitBranchChangesAdapter(ScrubRig.Git).Between(repo.Path, baseSha, head, Token);

        Assert.False(changes.IsError);
        Assert.Equal([("q\"x.txt", 1, "secret")], changes.Value.AddedLines.Select(static l => (l.Path, l.Line, l.Text)));
    }

    [Fact, Trait("Lane", "integration")]
    public async Task The_branch_changes_list_literal_paths_in_ordinal_order_when_git_quotes_names()
    {
        using var repo = await TempGitRepo.Create();
        await Commit(repo, "q\tx.txt", "old\n");
        await Commit(repo, "q\nx.txt", "remove\n");
        var baseSha = await repo.Git("rev-parse", "HEAD");
        _ = await repo.Git("rm", "q\nx.txt");
        await Commit(repo, "q\tx.txt", "new\n");
        await Commit(repo, "q\\x.txt", "backslash\n");
        await Commit(repo, "q\"x.txt", "quote\n");
        var head = await repo.Git("rev-parse", "HEAD");

        var changes = await new GitBranchChangesAdapter(ScrubRig.Git).Between(repo.Path, baseSha, head, Token);

        Assert.False(changes.IsError);
        Assert.Equal(
            [("q\tx.txt", ChangeKind.Modified), ("q\nx.txt", ChangeKind.Deleted), ("q\"x.txt", ChangeKind.Added), ("q\\x.txt", ChangeKind.Added)],
            changes.Value.Files.Select(static f => (f.Path, f.Kind)));
    }

    [Fact, Trait("Lane", "integration")]
    public async Task Staged_reads_the_added_lines_of_a_file_whose_name_git_quotes()
    {
        using var repo = await TempGitRepo.Create();
        await File.WriteAllTextAsync(Path.Combine(repo.Path, "q\"x.txt"), "secret\n", Token);
        _ = await repo.Git("add", "q\"x.txt");

        var staged = await new GitPreCommit(ScrubRig.Git).StagedAddedLines(repo.Path, Token);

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

        var added = await new GitDiffContent(ScrubRig.Git).AddedLines(Path.Combine(repo.Path, "sub"), baseSha, "HEAD", Token);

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

        var changes = await new GitBranchChangesAdapter(ScrubRig.Git).Between(Path.Combine(repo.Path, "sub"), baseSha, head, Token);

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

        var staged = await new GitPreCommit(ScrubRig.Git).StagedAddedLines(Path.Combine(repo.Path, "sub"), Token);

        Assert.False(staged.IsError);
        Assert.Equal(_relativeLines, staged.Value.Select(static l => (l.Path, l.Line, l.Text)));
    }

    [Fact, Trait("Lane", "integration")]
    public async Task The_pr_secret_gate_reads_every_added_line_when_the_repo_config_fuses_hunks_and_empties_blank_context_lines()
    {
        using var repo = await TempGitRepo.Create();
        await Commit(repo, "f.txt", FusedBase);
        var baseSha = await repo.Git("rev-parse", "HEAD");
        await StageFusedChange(repo);
        await CommitStaged(repo);

        var added = await new GitDiffContent(ScrubRig.Git).AddedLines(repo.Path, baseSha, "HEAD", Token);

        Assert.False(added.IsError);
        Assert.Equal(_fusedLines, added.Value);
    }

    [Fact, Trait("Lane", "integration")]
    public async Task The_branch_changes_read_every_added_line_when_the_repo_config_fuses_hunks_and_empties_blank_context_lines()
    {
        using var repo = await TempGitRepo.Create();
        await Commit(repo, "f.txt", FusedBase);
        var baseSha = await repo.Git("rev-parse", "HEAD");
        await StageFusedChange(repo);
        await CommitStaged(repo);
        var head = await repo.Git("rev-parse", "HEAD");

        var changes = await new GitBranchChangesAdapter(ScrubRig.Git).Between(repo.Path, baseSha, head, Token);

        Assert.False(changes.IsError);
        Assert.Equal(_fusedLines, changes.Value.AddedLines.Select(static l => (l.Path, l.Line, l.Text)));
    }

    [Fact, Trait("Lane", "integration")]
    public async Task Staged_reads_every_added_line_when_the_repo_config_fuses_hunks_and_empties_blank_context_lines()
    {
        using var repo = await TempGitRepo.Create();
        await Commit(repo, "f.txt", FusedBase);
        await StageFusedChange(repo);

        var staged = await new GitPreCommit(ScrubRig.Git).StagedAddedLines(repo.Path, Token);

        Assert.False(staged.IsError);
        Assert.Equal(_fusedLines, staged.Value.Select(static l => (l.Path, l.Line, l.Text)));
    }

    // Sets the two config keys and stages a change to lines 2 and 4 of f.txt, around its blank line 3.
    private static async Task StageFusedChange(TempGitRepo repo)
    {
        _ = await repo.Git("config", "diff.interHunkContext", "3");
        _ = await repo.Git("config", "diff.suppressBlankEmpty", "true");
        await File.WriteAllTextAsync(Path.Combine(repo.Path, "f.txt"), "a\nB1\n\nMADEUP\nd\n", Token);
        _ = await repo.Git("add", "f.txt");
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
