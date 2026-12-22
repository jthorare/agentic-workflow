using Aw.Context.Core;
using Aw.Context.Core.Engine;
using Aw.Context.Core.Extract;
using Aw.Context.Infrastructure.Extract;
using Aw.Context.Infrastructure.Git;
using Aw.Context.Testing.Extract;

namespace Aw.Context.Tests.Infrastructure;

[Trait("Lane", "integration")]
public sealed class GitRepoReaderContractTests : RepoReaderContract, IDisposable
{
    private readonly List<TempGitRepo> _repos = [];

    public void Dispose() => _repos.ForEach(r => r.Dispose());

    protected override IRepoReader CreateReader(out ContextRepo repo, out string commit)
    {
        var temp = new TempGitRepo(Committed);
        _repos.Add(temp);
        repo = temp.Repo;
        commit = temp.Head;
        return new GitRepoReader(new GitCli());
    }

    protected override IRepoReader CreateChangeReader(out ContextRepo repo, out ChangeWorld world)
    {
        var temp = new TempGitRepo(Committed);
        _repos.Add(temp);
        repo = temp.Repo;
        world = ChangeWorlds.Build(temp);
        return new GitRepoReader(new GitCli());
    }

    [Fact, Trait("Lane", "integration")]
    public async Task RemovedPaths_lists_a_file_deleted_in_history_and_omits_one_added_back_or_denied()
    {
        using var temp = new TempGitRepo(Committed);
        foreach (var name in new[] { "gone.ts", "back.ts", ".env", "moved.ts" })
        {
            await File.WriteAllTextAsync(Path.Combine(temp.Path, name), name, TestContext.Current.CancellationToken);
        }

        _ = temp.Run("add", "-A");
        _ = temp.Run("commit", "-q", "-m", "add");
        _ = temp.Run("rm", "-q", "gone.ts", "back.ts", ".env");
        _ = temp.Run("mv", "moved.ts", "moved-to.ts");
        _ = temp.Run("commit", "-q", "-m", "remove");
        await File.WriteAllTextAsync(Path.Combine(temp.Path, "back.ts"), "again", TestContext.Current.CancellationToken);
        _ = temp.Run("add", "-A");
        _ = temp.Run("commit", "-q", "-m", "back");
        var head = temp.Run("rev-parse", "HEAD");

        var removed = await new GitRepoReader(new GitCli()).RemovedPaths(temp.Repo, head, TestContext.Current.CancellationToken);

        Assert.True(removed.IsSuccess, removed.IsError ? removed.Error.Message : string.Empty);
        Assert.Equal(["gone.ts", "moved.ts"], removed.Value);
    }

    [Fact, Trait("Lane", "integration")]
    public async Task Changes_ignores_the_repos_diff_renames_setting()
    {
        using var temp = new TempGitRepo(Committed);
        var world = ChangeWorlds.Build(temp);
        _ = temp.Run("config", "diff.renames", "copies");
        var reader = new GitRepoReader(new GitCli());

        var changes = await reader.Changes(temp.Repo, new DiffRange(world.Head, world.RenameHead), TestContext.Current.CancellationToken);

        Assert.True(changes.IsSuccess, changes.IsError ? changes.Error.Message : string.Empty);
        Assert.Equal(world.RenameExpected, changes.Value.Files);
    }

    [Fact, Trait("Lane", "integration")]
    public async Task An_abbreviated_sha_that_is_also_a_branch_name_is_110_never_the_branch()
    {
        using var temp = new TempGitRepo(Committed);
        var world = ChangeWorlds.Build(temp);
        var shadow = world.Base[..7];
        _ = temp.Run("branch", shadow, world.Head);   // why: git resolves a ref called like the abbreviation before the object
        var reader = new GitRepoReader(new GitCli());

        var viaRef = await reader.Changes(temp.Repo, new DiffRange(shadow, world.Head), TestContext.Current.CancellationToken);
        var full = await reader.Changes(temp.Repo, new DiffRange(world.Base, world.Head), TestContext.Current.CancellationToken);

        Assert.Equal(ContextErrors.CommitUnknown.Code, viaRef.Error.Code);
        Assert.Contains("full sha", viaRef.Error.Message, StringComparison.Ordinal);
        Assert.True(full.IsSuccess);
    }

    [Fact, Trait("Lane", "integration")]
    public async Task Changes_never_reads_the_working_tree()
    {
        using var temp = new TempGitRepo(Committed);
        var world = ChangeWorlds.Build(temp);
        await File.WriteAllTextAsync(Path.Combine(temp.Path, "README.md"), "dirty and uncommitted\n", TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(Path.Combine(temp.Path, "untracked.ts"), "x\n", TestContext.Current.CancellationToken);
        var reader = new GitRepoReader(new GitCli());

        var changes = await reader.Changes(temp.Repo, new DiffRange(world.MergeBase, world.MergeBase), TestContext.Current.CancellationToken);
        var branch = await reader.Changes(temp.Repo, new DiffRange(world.Base, world.Head), TestContext.Current.CancellationToken);

        Assert.Empty(changes.Value.Files);
        Assert.DoesNotContain(branch.Value.Files, f => string.Equals(f.Path, "untracked.ts", StringComparison.Ordinal));
    }

    [Fact, Trait("Lane", "integration")]
    public async Task Changes_reads_a_path_with_spaces_and_non_ascii_characters_as_written()
    {
        using var temp = new TempGitRepo(Committed);
        var odd = "docs/dé tail \u00fcber.md";
        await File.WriteAllTextAsync(Path.Combine(temp.Path, "docs", "dé tail \u00fcber.md"), "x\n", TestContext.Current.CancellationToken);
        _ = temp.Run("add", "-A");
        _ = temp.Run("commit", "-q", "-m", "odd name");
        var reader = new GitRepoReader(new GitCli());

        var changes = await reader.Changes(temp.Repo, new DiffRange(temp.Head, temp.Run("rev-parse", "HEAD")), TestContext.Current.CancellationToken);

        Assert.Equal([odd], changes.Value.Files.Select(f => f.Path), StringComparer.Ordinal);
    }

    [Fact, Trait("Lane", "integration")]
    public async Task Batch_reads_preserve_order_and_duplicates_and_refuse_partial_results()
    {
        var reader = CreateReader(out var repo, out var commit);
        var ct = TestContext.Current.CancellationToken;
        const string path = "src/commands/registry.ts";
        var files = await reader.ReadBatch(repo, commit, [path, "README.md", path], ct);
        Assert.Equal([new RepoFile(path, Files[path]), new RepoFile("README.md", Files["README.md"]), new RepoFile(path, Files[path])], files.Value);
        foreach (var bad in new[] { ".env", "../README.md", "missing.ts" })
        {
            var failed = await reader.ReadBatch(repo, commit, [path, bad], ct);
            Assert.Equal("SND-CONTEXT-048", failed.Error.Code);
        }
    }

    [Fact, Trait("Lane", "integration")]
    public async Task A_build_reads_the_commit_never_the_working_tree()
    {
        using var temp = new TempGitRepo(Files);
        await File.WriteAllTextAsync(Path.Combine(temp.Path, "src", "commands", "registry.ts"), "edited and uncommitted\n", TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(Path.Combine(temp.Path, "untracked.ts"), "x\n", TestContext.Current.CancellationToken);
        var reader = new GitRepoReader(new GitCli());

        var text = await reader.Read(temp.Repo, temp.Head, "src/commands/registry.ts", TestContext.Current.CancellationToken);
        var listed = await reader.ListFiles(temp.Repo, temp.Head, TestContext.Current.CancellationToken);

        var batch = await reader.ReadBatch(temp.Repo, temp.Head, ["src/commands/registry.ts"], TestContext.Current.CancellationToken);
        Assert.Equal(text.Value, Assert.Single(batch.Value).Text);
        Assert.Equal(Files["src/commands/registry.ts"], text.Value);
        Assert.DoesNotContain("untracked.ts", listed.Value, StringComparer.Ordinal);
    }

    [Fact, Trait("Lane", "integration")]
    public async Task ReadEach_gives_the_text_a_single_read_gives_for_odd_files()
    {
        var ct = TestContext.Current.CancellationToken;
        using var temp = new TempGitRepo(Files);
        var odd = new Dictionary<string, byte[]>(StringComparer.Ordinal)
        {
            ["bom.ts"] = [0xEF, 0xBB, 0xBF, .. "links"u8],
            ["latin1.ts"] = [.. "links "u8, 0xE9, 0xFF, (byte)'\n'],
            ["cut-short.ts"] = [.. "links "u8, 0xE2, 0x82],
            ["crlf.ts"] = [.. "links\r\nlinks\r\n"u8],
            ["nul.ts"] = [.. "links"u8, 0, .. "links"u8],
            ["empty.ts"] = [],
            ["d\u00e9 tail [x].ts"] = [.. "links"u8],
            ["-dash.ts"] = [.. "links"u8],
            ["big.ts"] = [.. Enumerable.Repeat("\u20ac links "u8.ToArray(), 60_000).SelectMany(b => b)],
        };
        foreach (var (name, bytes) in odd)
        {
            await File.WriteAllBytesAsync(Path.Combine(temp.Path, name), bytes, ct);
        }

        _ = temp.Run("add", "-A");
        _ = temp.Run("commit", "-q", "-m", "odd");
        var head = temp.Run("rev-parse", "HEAD");
        var reader = new GitRepoReader(new GitCli());
        var taken = new Dictionary<string, string?>(StringComparer.Ordinal);

        var read = await reader.ReadEach(temp.Repo, head, [.. odd.Keys], new FileTake(int.MaxValue / 2, taken.Add), ct);

        Assert.True(read.IsSuccess);
        foreach (var name in odd.Keys)
        {
            Assert.Equal((await reader.Read(temp.Repo, head, name, ct)).Value, taken[name]);
        }
    }

    [Fact, Trait("Lane", "integration")]
    public async Task ReadEach_stops_handing_over_when_it_is_cancelled()
    {
        var reader = CreateReader(out var repo, out var commit);
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        var taken = new List<string>();

        _ = await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await reader.ReadEach(repo, commit, [.. Enumerable.Repeat("README.md", 20_000)], new FileTake(100, (path, _) =>
        {
            taken.Add(path);
            if (taken.Count == 2)
            {
                stop.Cancel();
            }
        }), stop.Token));
        var atReturn = taken.Count;
        await Task.Yield();

        Assert.InRange(atReturn, 2, 19_999);
        Assert.Equal(atReturn, taken.Count);
    }

    [Fact, Trait("Lane", "integration")]
    public async Task ReadEach_is_unreadable_when_git_stops_halfway_and_keeps_what_it_handed_over()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "the stand-in git is a shell script");
        using var temp = new TempGitRepo(Files);
        var script = Path.Combine(temp.Path, "half-git.sh");
        await File.WriteAllTextAsync(script, "case \"$*\" in *--batch*) git \"$@\" | head -c 80;; *) exec git \"$@\";; esac\n", TestContext.Current.CancellationToken);
        var taken = new List<(string, string?)>();

        var read = await new GitRepoReader(new GitCli(["/bin/sh", script], TimeSpan.FromSeconds(2)))
            .ReadEach(temp.Repo, temp.Head, ["README.md", "docs/guide.md", "src/commands/registry.ts"], new FileTake(100, (path, text) => taken.Add((path, text))), TestContext.Current.CancellationToken);

        Assert.Equal("SND-CONTEXT-048", read.Error.Code);
        Assert.Equal([("README.md", Files["README.md"])], taken);
    }
}
