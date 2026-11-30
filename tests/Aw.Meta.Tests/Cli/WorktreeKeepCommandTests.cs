using System.Globalization;
using System.Text.Json;

namespace Aw.Meta.Tests.Cli;

/// <summary>Issue 4604 over real git: a tree kept with worktree-keep outlives the merge-run sweep of its pull request, and goes with the first sweep after its release.</summary>
[System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
public sealed class WorktreeKeepCommandTests : IDisposable
{
    private readonly WorktreeLab _lab = new();
    private string _feat = string.Empty;

    // Pull request 7 (branch feat) is open with a worktree; `gh pr merge 7` lands its head on main and flips it to MERGED, as GitHub would.
    private async Task Open()
    {
        await _lab.Init();
        var head = await _lab.Branch("feat", pr: 7);
        _feat = _lab.Tree("feat");
        await _lab.Team(roots: [_lab.Root]);
        await _lab.Gh((7, "OPEN", "feat"));
        await File.WriteAllTextAsync(
            Path.Combine(_lab.GhState, "merge-7.sh"),
            $"git -C '{_lab.Repo}' push -q origin {head}:refs/heads/main && sed -i.bak 's/\"state\":\"OPEN\"/\"state\":\"MERGED\"/' '{_lab.GhState}/view-7.json' && sed -i.bak 's/\"number\":7,\"state\":\"OPEN\"/\"number\":7,\"state\":\"MERGED\"/' '{_lab.GhState}/list.json'\n",
            TestContext.Current.CancellationToken);
    }

    private string Porcelain() => WorktreeLab.GitOut(_lab.Repo, "worktree", "list", "--porcelain");

    [Fact, Trait("Lane", "integration")]
    public async Task A_kept_tree_outlives_its_merge_and_goes_with_the_first_sweep_after_its_release()
    {
        await Open();

        var keep = await _lab.Cli.Run("worktree-keep", _feat, "--reason", "shots queued");

        Assert.True(keep.Exit == 0, keep.Out + keep.Err);
        Assert.Matches(@"^kept: \S*feat \(shots queued\)\s*$", keep.Out);
        Assert.Contains("locked shots queued", Porcelain(), StringComparison.Ordinal);

        Assert.Equal(0, (await _lab.Cli.Run("gate-run", "7")).Exit);
        var merge = await _lab.Cli.Run("merge-run", "7");

        Assert.True(merge.Out.Contains("MERGED #7", StringComparison.Ordinal), merge.Out + merge.Err);
        Assert.Matches(@"kept 1 \(\S*feat: locked \(git worktree lock\): shots queued", merge.Out);
        Assert.True(Directory.Exists(_feat));

        var release = await _lab.Cli.Run("worktree-keep", _feat, "--release");

        Assert.True(release.Exit == 0, release.Out + release.Err);
        Assert.Matches(@"^released: \S*feat\s*$", release.Out);
        Assert.DoesNotContain("locked", Porcelain(), StringComparison.Ordinal);

        var sweep = await _lab.Cli.Run("worktree-sweep", "--pr", "7");

        Assert.False(Directory.Exists(_feat), sweep.Out + sweep.Err);
    }

    [Fact, Trait("Lane", "integration")]
    public async Task Keeping_twice_replaces_the_reason_and_releasing_twice_is_ok()
    {
        await Open();
        _ = await _lab.Cli.Run("worktree-keep", _feat, "--reason", "shots queued");

        var again = await _lab.Cli.Run("worktree-keep", _feat, "--reason", "perf run queued");

        Assert.True(again.Exit == 0, again.Out + again.Err);
        Assert.Matches("^kept: \\S*feat \\(perf run queued\\); replaced \"shots queued\"\\s*$", again.Out);
        Assert.Contains("locked perf run queued", Porcelain(), StringComparison.Ordinal);

        _ = await _lab.Cli.Run("worktree-keep", _feat, "--release");
        var second = await _lab.Cli.Run("worktree-keep", _feat, "--release");

        Assert.True(second.Exit == 0, second.Out + second.Err);
        Assert.Matches(@"^released: \S*feat \(was not kept\)\s*$", second.Out);
    }

    [Fact, Trait("Lane", "integration")]
    public async Task Keeping_again_with_the_same_reason_says_unchanged_and_leaves_the_lock()
    {
        await Open();
        _ = await _lab.Cli.Run("worktree-keep", _feat, "--reason", "shots queued");

        var again = await _lab.Cli.Run("worktree-keep", _feat, "--reason", "shots queued");

        Assert.True(again.Exit == 0, again.Out + again.Err);
        Assert.Matches(@"^kept: \S*feat \(shots queued\); unchanged\s*$", again.Out);
        Assert.Contains("locked shots queued", Porcelain(), StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "integration")]
    public async Task A_reason_git_quotes_reads_back_as_typed_in_the_list_the_sweep_the_merge_and_the_replaced_text()
    {
        const string Typed = "k\u00e4se \"shots\" in c:\\tmp";
        await Open();

        var keep = await _lab.Cli.Run("worktree-keep", _feat, "--reason", Typed);

        Assert.True(keep.Exit == 0, keep.Out + keep.Err);
        Assert.Contains("locked \"k\\303\\244se \\\"shots\\\" in c:\\\\tmp\"", Porcelain(), StringComparison.Ordinal);   // what git stores and prints
        var list = await _lab.Cli.Run("worktree-list");
        var sweep = await _lab.Cli.Run("worktree-sweep", "--dry-run");
        Assert.Contains("locked (git worktree lock): " + Typed, list.Out, StringComparison.Ordinal);
        Assert.Contains("locked (git worktree lock): " + Typed, sweep.Out, StringComparison.Ordinal);

        Assert.Equal(0, (await _lab.Cli.Run("gate-run", "7")).Exit);
        var merge = await _lab.Cli.Run("merge-run", "7");

        Assert.True(merge.Out.Contains("locked (git worktree lock): " + Typed, StringComparison.Ordinal), merge.Out + merge.Err);

        var same = await _lab.Cli.Run("worktree-keep", _feat, "--reason", Typed);
        var other = await _lab.Cli.Run("worktree-keep", _feat, "--reason", "perf run queued", "--json");

        Assert.EndsWith("; unchanged", same.Out.TrimEnd(), StringComparison.Ordinal);
        using var document = JsonDocument.Parse(other.Out);
        Assert.Equal(Typed, document.RootElement.GetProperty("previousReason").GetString());
    }

    [Theory, Trait("Lane", "integration")]
    [InlineData("-")]
    [InlineData("--")]
    [InlineData("--force")]
    [InlineData("-f until the shots land")]
    public async Task A_reason_that_starts_with_a_dash_reaches_git_as_the_reason(string reason)
    {
        await Open();

        var keep = await _lab.Cli.Run("worktree-keep", _feat, "--reason", reason);

        Assert.True(keep.Exit == 0, keep.Out + keep.Err);
        Assert.EndsWith("feat (" + reason + ")", keep.Out.TrimEnd(), StringComparison.Ordinal);
        Assert.Contains("\nlocked " + reason + "\n", Porcelain() + "\n", StringComparison.Ordinal);
        Assert.True(Directory.Exists(_feat));

        var release = await _lab.Cli.Run("worktree-keep", _feat, "--release");

        Assert.True(release.Exit == 0, release.Out + release.Err);
        Assert.DoesNotContain("locked", Porcelain(), StringComparison.Ordinal);
    }

    // Issue 4604: the command runner keeps the last 64 KiB of a command's output, and "git worktree list --porcelain" passes that with
    // some 500 worktrees. The list then lost its head: the main worktree and the trees listed first.
    [Fact, Trait("Lane", "integration")]
    public async Task A_tree_at_the_head_of_a_worktree_list_longer_than_64_KiB_is_still_found()
    {
        await Open();
        var head = WorktreeLab.GitOut(_lab.Repo, "rev-parse", "HEAD");
        for (var i = 0; i < 500; i++)
        {
            // git lists a worktree from its admin directory alone, so 500 of those stand in for 500 checkouts. git sorts by path: "feat" comes before "zz-".
            var name = string.Create(CultureInfo.InvariantCulture, $"zz-fake-{i:D3}");
            var admin = Path.Combine(_lab.Repo, ".git", "worktrees", name);
            _ = Directory.CreateDirectory(admin);
            await File.WriteAllTextAsync(Path.Combine(admin, "gitdir"), Path.Combine(_lab.Root, name + "-" + new string('x', 80), ".git") + "\n", TestContext.Current.CancellationToken);
            await File.WriteAllTextAsync(Path.Combine(admin, "HEAD"), head + "\n", TestContext.Current.CancellationToken);
            await File.WriteAllTextAsync(Path.Combine(admin, "commondir"), "../..\n", TestContext.Current.CancellationToken);
        }

        var listed = Porcelain();
        Assert.True(listed.Length > 64 * 1024, string.Create(CultureInfo.InvariantCulture, $"the list is {listed.Length} characters"));
        Assert.True(listed.IndexOf("worktree " + _feat + "\n", StringComparison.Ordinal) < listed.Length - (64 * 1024), "the kept tree is not in the first part of the list");

        var keep = await _lab.Cli.Run("worktree-keep", _feat, "--reason", "shots queued");

        Assert.True(keep.Exit == 0, keep.Out + keep.Err);
        Assert.Contains("locked shots queued", Porcelain(), StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "integration")]
    public async Task The_shared_checkout_and_a_path_that_is_no_worktree_are_refused()
    {
        await Open();

        var main = await _lab.Cli.Run("worktree-keep", _lab.Repo, "--reason", "shots queued");
        var none = await _lab.Cli.Run("worktree-keep", _lab.Cli.File("elsewhere"), "--reason", "shots queued");

        Assert.Equal(2, main.Exit);
        Assert.StartsWith("AW-META-029: ", main.Err, StringComparison.Ordinal);
        Assert.Equal(2, none.Exit);
        Assert.StartsWith("AW-META-029: ", none.Err, StringComparison.Ordinal);
        Assert.DoesNotContain("locked", Porcelain(), StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "integration")]
    public async Task A_keep_without_a_reason_and_a_release_with_one_are_usage_errors()
    {
        await Open();

        var bare = await _lab.Cli.Run("worktree-keep", _feat);
        var both = await _lab.Cli.Run("worktree-keep", _feat, "--release", "--reason", "shots queued");
        var json = await _lab.Cli.Run("worktree-keep", _feat, "--reason", "shots queued", "--json");

        Assert.Equal(2, bare.Exit);
        Assert.StartsWith("AW-META-001: ", bare.Err, StringComparison.Ordinal);
        Assert.Equal(2, both.Exit);
        Assert.StartsWith("AW-META-001: ", both.Err, StringComparison.Ordinal);
        Assert.Equal(0, json.Exit);
        using var document = JsonDocument.Parse(json.Out);
        Assert.True(document.RootElement.GetProperty("kept").GetBoolean());
        Assert.Equal("shots queued", document.RootElement.GetProperty("reason").GetString());
        Assert.False(document.RootElement.GetProperty("wasKept").GetBoolean());
    }

    public void Dispose() => _lab.Dispose();
}
