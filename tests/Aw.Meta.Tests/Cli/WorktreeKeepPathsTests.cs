namespace Aw.Meta.Tests.Cli;

/// <summary>Issue 4604 over real git: the ways a lane can name its tree to worktree-keep, the trees it refuses, and a lock set by hand.</summary>
[System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
public sealed class WorktreeKeepPathsTests : IDisposable
{
    private readonly WorktreeLab _lab = new();
    private string _feat = string.Empty;

    // Pull request 7 (branch feat) is open with a worktree under the allowed root.
    private async Task Open()
    {
        await _lab.Init();
        _ = await _lab.Branch("feat", pr: 7);
        _feat = _lab.Tree("feat");
        await _lab.Team(roots: [_lab.Root]);
        await _lab.Gh((7, "OPEN", "feat"));
    }

    private string Porcelain() => WorktreeLab.GitOut(_lab.Repo, "worktree", "list", "--porcelain");

    private async Task AssertKeepsFeat(string path)
    {
        var keep = await _lab.Cli.Run("worktree-keep", path, "--reason", "shots queued");

        Assert.True(keep.Exit == 0, keep.Out + keep.Err);
        Assert.Matches(@"^kept: \S*/aw-wt/feat \(shots queued\)\s*$", keep.Out);
        Assert.Contains("locked shots queued", Porcelain(), StringComparison.Ordinal);

        var release = await _lab.Cli.Run("worktree-keep", path, "--release");

        Assert.True(release.Exit == 0, release.Out + release.Err);
        Assert.Matches(@"^released: \S*/aw-wt/feat\s*$", release.Out);
        Assert.DoesNotContain("locked", Porcelain(), StringComparison.Ordinal);
    }

    private async Task AssertRefused(string path, string why)
    {
        var keep = await _lab.Cli.Run("worktree-keep", path, "--reason", "shots queued");

        Assert.True(keep.Exit == 2, keep.Out + keep.Err);
        Assert.StartsWith("AW-META-029: ", keep.Err, StringComparison.Ordinal);
        Assert.Contains(why, keep.Err, StringComparison.Ordinal);
        Assert.DoesNotContain("locked", Porcelain(), StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "integration")]
    public async Task A_directory_inside_the_tree_keeps_and_releases_the_tree()
    {
        await Open();
        var inside = Directory.CreateDirectory(Path.Combine(_feat, "docs", "shots")).FullName;

        await AssertKeepsFeat(inside);
    }

    [Fact, Trait("Lane", "integration")]
    public async Task A_symlink_to_the_tree_keeps_and_releases_the_tree()
    {
        await Open();
        var link = _lab.Cli.File("link-to-tree");
        _ = Directory.CreateSymbolicLink(link, _feat);

        await AssertKeepsFeat(link);
    }

    [Fact, Trait("Lane", "integration")]
    public async Task A_relative_path_is_read_from_the_current_directory()
    {
        await Open();
        var relative = Path.GetRelativePath(Environment.CurrentDirectory, _feat);
        Assert.False(Path.IsPathRooted(relative), relative);

        await AssertKeepsFeat(relative);
    }

    [Fact, Trait("Lane", "integration")]
    public async Task A_trailing_slash_names_the_same_tree()
    {
        await Open();

        await AssertKeepsFeat(_feat + "/");
    }

    [Fact, Trait("Lane", "integration")]
    public async Task A_directory_inside_the_shared_checkout_is_refused_as_the_checkout_is()
    {
        await Open();
        var inside = Directory.CreateDirectory(Path.Combine(_lab.Repo, "docs")).FullName;

        await AssertRefused(inside, "no sweep removes it");
    }

    [Fact, Trait("Lane", "integration")]
    public async Task A_gate_tree_is_refused()
    {
        await Open();
        Assert.Equal(0, (await _lab.Cli.Run("gate-run", "7")).Exit);
        var gateTree = Path.Combine(_lab.Cli.File("meta"), "gates", "7", "tree");
        Assert.True(Directory.Exists(gateTree));

        await AssertRefused(gateTree, "is a gate tree");
    }

    [Fact, Trait("Lane", "integration")]
    public async Task A_tree_outside_the_allowed_roots_is_refused_and_a_lock_set_by_hand_on_it_is_not_released()
    {
        await Open();
        _ = await _lab.Branch("away");
        var away = _lab.Tree("away", root: _lab.Cli.File("elsewhere"));

        await AssertRefused(away, "outside the allowed worktree roots");

        WorktreeLab.Git(_lab.Repo, "worktree", "lock", "--reason", "on a usb disk", away);
        var release = await _lab.Cli.Run("worktree-keep", away, "--release");

        Assert.True(release.Exit == 2, release.Out + release.Err);
        Assert.StartsWith("AW-META-029: ", release.Err, StringComparison.Ordinal);
        Assert.Contains("locked on a usb disk", Porcelain(), StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "integration")]
    public async Task A_lock_set_by_hand_with_no_reason_is_replaced_and_the_text_says_so()
    {
        await Open();
        WorktreeLab.Git(_lab.Repo, "worktree", "lock", _feat);

        var keep = await _lab.Cli.Run("worktree-keep", _feat, "--reason", "shots queued");

        Assert.True(keep.Exit == 0, keep.Out + keep.Err);
        Assert.Matches(@"^kept: \S*feat \(shots queued\); replaced a lock with no reason\s*$", keep.Out);
        Assert.Contains("locked shots queued", Porcelain(), StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "integration")]
    public async Task A_lock_set_by_hand_with_a_reason_is_replaced_and_one_release_frees_the_tree()
    {
        await Open();
        WorktreeLab.Git(_lab.Repo, "worktree", "lock", "--reason", "on a usb disk", _feat);

        var keep = await _lab.Cli.Run("worktree-keep", _feat, "--reason", "shots queued");
        var release = await _lab.Cli.Run("worktree-keep", _feat, "--release");

        Assert.Matches("^kept: \\S*feat \\(shots queued\\); replaced \"on a usb disk\"\\s*$", keep.Out);
        Assert.True(release.Exit == 0, release.Out + release.Err);
        Assert.DoesNotContain("locked", Porcelain(), StringComparison.Ordinal);
    }

    // Review of #4673: the decoded reason of a hand-set lock went to the terminal raw, a line break and an ESC included.
    [Fact, Trait("Lane", "integration")]
    public async Task A_hand_set_reason_with_a_line_break_and_an_escape_byte_prints_on_one_line_with_the_byte_escaped()
    {
        await Open();
        WorktreeLab.Git(_lab.Repo, "worktree", "lock", "--reason", "usb disk\nback on monday\u001b[0m", _feat);

        var list = await _lab.Cli.Run("worktree-list", "--no-fetch");
        var keep = await _lab.Cli.Run("worktree-keep", _feat, "--reason", "shots queued");

        Assert.Contains(@"locked (git worktree lock): usb disk back on monday\x1B[0m", list.Out, StringComparison.Ordinal);
        Assert.DoesNotContain('\u001b', list.Out);
        Assert.True(keep.Exit == 0, keep.Out + keep.Err);
        Assert.Matches(@"^kept: \S*feat \(shots queued\); replaced ""usb disk back on monday\\x1B\[0m""\s*$", keep.Out);
    }

    // Issue 4604: U+2028 and U+2029 break the line in a terminal like a line feed does, and char.IsControl is false for both.
    [Fact, Trait("Lane", "integration")]
    public async Task A_hand_set_reason_with_a_line_separator_prints_escaped_in_the_list_and_the_replaced_text()
    {
        await Open();
        WorktreeLab.Git(_lab.Repo, "worktree", "lock", "--reason", "usb disk\u2028back on monday\u2029", _feat);

        var list = await _lab.Cli.Run("worktree-list", "--no-fetch");
        var keep = await _lab.Cli.Run("worktree-keep", _feat, "--reason", "shots queued");

        Assert.Contains(@"locked (git worktree lock): usb disk\u2028back on monday\u2029", list.Out, StringComparison.Ordinal);
        Assert.DoesNotContain('\u2028', list.Out);
        Assert.DoesNotContain('\u2029', list.Out);
        Assert.True(keep.Exit == 0, keep.Out + keep.Err);
        Assert.Matches(@"^kept: \S*feat \(shots queued\); replaced ""usb disk\\u2028back on monday\\u2029""\s*$", keep.Out);
        Assert.DoesNotContain('\u2028', keep.Out);
    }

    [Fact, Trait("Lane", "integration")]
    public async Task A_typed_reason_with_a_line_separator_is_a_usage_error_and_locks_nothing()
    {
        await Open();

        var keep = await _lab.Cli.Run("worktree-keep", _feat, "--reason", "shots\u2028queued");

        Assert.True(keep.Exit == 2, keep.Out + keep.Err);
        Assert.StartsWith("AW-META-001: ", keep.Err, StringComparison.Ordinal);
        Assert.Contains("U+2028", keep.Err, StringComparison.Ordinal);
        Assert.DoesNotContain('\u2028', keep.Err);
        Assert.DoesNotContain("locked", Porcelain(), StringComparison.Ordinal);
    }

    // Issue 4604: the list and the sweep say how long a lock has stood, read from the time of git's own lock file. The tree is still kept.
    [Fact, Trait("Lane", "integration")]
    public async Task The_list_and_the_sweep_say_how_long_a_lock_has_stood()
    {
        await Open();
        _ = await _lab.Cli.Run("worktree-keep", _feat, "--reason", "shots queued");
        var lockFile = Path.Combine(_lab.Repo, ".git", "worktrees", "feat", "locked");
        Assert.True(File.Exists(lockFile), lockFile);
        File.SetLastWriteTimeUtc(lockFile, new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc));

        var list = await _lab.Cli.Run("worktree-list", "--no-fetch");
        var sweep = await _lab.Cli.Run("worktree-sweep", "--dry-run");

        Assert.Matches(@"locked for \d+ d \(git worktree lock\): shots queued", list.Out);
        Assert.Matches(@"locked for \d+ d \(git worktree lock\): shots queued", sweep.Out);
        Assert.True(Directory.Exists(_feat));
    }

    [Fact, Trait("Lane", "integration")]
    public async Task A_typed_reason_with_an_escape_byte_is_a_usage_error_and_locks_nothing()
    {
        await Open();

        var keep = await _lab.Cli.Run("worktree-keep", _feat, "--reason", "shots\u001b[31m queued");

        Assert.True(keep.Exit == 2, keep.Out + keep.Err);
        Assert.StartsWith("AW-META-001: ", keep.Err, StringComparison.Ordinal);
        Assert.Contains("control character", keep.Err, StringComparison.Ordinal);
        Assert.DoesNotContain('\u001b', keep.Err);
        Assert.DoesNotContain("locked", Porcelain(), StringComparison.Ordinal);
    }

    public void Dispose() => _lab.Dispose();
}
