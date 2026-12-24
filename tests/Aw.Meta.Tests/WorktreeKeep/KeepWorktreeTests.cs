using Aw.Kernel;
using Aw.Meta.Core;
using Aw.Meta.Core.Commands;
using Aw.Meta.Core.Config;
using Aw.Meta.Core.Worktrees;
using Aw.Meta.Features.WorktreeKeep;
using Aw.Meta.Testing;

namespace Aw.Meta.Tests.WorktreeKeep;

/// <summary>Issue 4604: worktree-keep locks a lane's tree with a reason so no sweep removes it, and releases it again.</summary>
public sealed class KeepWorktreeTests
{
    private const string Lane = "/work/.claude/worktrees/lane";
    private const string GateTree = "/state/meta/gates/7/tree";
    private const string Elsewhere = "/elsewhere/lane";
    private const string Main = "worktree /work\nHEAD aaaaaaa\nbranch refs/heads/main\n";
    private readonly MetaWorld _world = new();

    private static string Tree(string path, string? locked = null) =>
        "\nworktree " + path + "\nHEAD bbbbbbb\nbranch refs/heads/feat\n" + (locked is null ? string.Empty : locked.Length == 0 ? "locked\n" : "locked " + locked + "\n");

    // git lists <porcelain>; lock and unlock succeed. Nothing else is scripted, so any other call fails.
    private async Task<Result<KeepWorktreeResponse>> Run(string porcelain, KeepWorktreeRequest request)
    {
        _ = _world.Runner.When("worktree list --porcelain", porcelain).When("worktree lock", string.Empty).When("worktree unlock", string.Empty);
        await _world.Ready();
        return await Service().Handle(request, CancellationToken.None);
    }

    private KeepWorktreeService Service() => new(_world.Config, new WorktreeKeeper(_world.Repo, _world.Paths, _world.WorktreeFiles));

    private List<string> LockCalls() => [.. _world.Runner.Lines.Where(static l => l.Contains("worktree lock", StringComparison.Ordinal) || l.Contains("worktree unlock", StringComparison.Ordinal))];

    private async Task AssertRefused(string porcelain, string path, string why)
    {
        var result = await Run(porcelain, new KeepWorktreeRequest(path, "shots queued"));

        Assert.True(result.IsError);
        Assert.Equal(MetaErrors.WorktreeNotKeepable.Code, result.Error.Code);
        Assert.Contains(why, result.Error.Message, StringComparison.Ordinal);
        Assert.Empty(LockCalls());
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Keep_locks_the_tree_with_the_reason()
    {
        var result = await Run(Main + Tree(Lane), new KeepWorktreeRequest(Lane, "shots queued"));

        Assert.True(result.IsSuccess);
        Assert.Equal(new KeepWorktreeResponse(Lane, Kept: true, "shots queued", WasKept: false, PreviousReason: null), result.Value);
        Assert.Equal(["git worktree lock --reason shots queued " + Lane], LockCalls());
        Assert.Equal("/work", _world.Runner.Requests[^1].Cwd);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Keep_on_a_tree_that_is_already_kept_replaces_the_reason()
    {
        var result = await Run(Main + Tree(Lane, locked: "old job"), new KeepWorktreeRequest(Lane, "shots queued"));

        Assert.True(result.IsSuccess);
        Assert.Equal(new KeepWorktreeResponse(Lane, Kept: true, "shots queued", WasKept: true, PreviousReason: "old job"), result.Value);
        Assert.Equal(["git worktree unlock " + Lane, "git worktree lock --reason shots queued " + Lane], LockCalls());
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Keep_with_the_reason_the_tree_already_has_makes_no_lock_and_no_unlock_call()
    {
        var result = await Run(Main + Tree(Lane, locked: "shots queued"), new KeepWorktreeRequest(Lane, " shots queued "));

        Assert.True(result.IsSuccess);
        Assert.Equal(new KeepWorktreeResponse(Lane, Kept: true, "shots queued", WasKept: true, PreviousReason: "shots queued"), result.Value);
        Assert.Empty(LockCalls());
    }

    [Fact, Trait("Lane", "unit")]
    public async Task The_worktree_list_is_read_whole_and_not_cut_to_the_default_output_tail()
    {
        _ = await Run(Main + Tree(Lane), new KeepWorktreeRequest(Lane, "shots queued"));

        var list = Assert.Single(_world.Runner.Requests, static r => string.Join(' ', r.Argv).Contains("worktree list --porcelain", StringComparison.Ordinal));
        Assert.Equal(int.MaxValue, list.TailCharacters);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Keep_trims_the_reason()
    {
        var result = await Run(Main + Tree(Lane), new KeepWorktreeRequest(Lane, "  shots queued "));

        Assert.Equal("shots queued", result.Value.Reason);
        Assert.Equal(["git worktree lock --reason shots queued " + Lane], LockCalls());
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Release_unlocks_the_tree()
    {
        var result = await Run(Main + Tree(Lane, locked: "shots queued"), new KeepWorktreeRequest(Lane, Release: true));

        Assert.True(result.IsSuccess);
        Assert.Equal(new KeepWorktreeResponse(Lane, Kept: false, Reason: null, WasKept: true, PreviousReason: "shots queued"), result.Value);
        Assert.Equal(["git worktree unlock " + Lane], LockCalls());
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Release_on_a_tree_that_is_not_kept_is_ok_and_calls_no_unlock()
    {
        var result = await Run(Main + Tree(Lane), new KeepWorktreeRequest(Lane, Release: true));

        Assert.True(result.IsSuccess);
        Assert.Equal(new KeepWorktreeResponse(Lane, Kept: false, Reason: null, WasKept: false, PreviousReason: null), result.Value);
        Assert.Empty(LockCalls());
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_path_git_resolves_to_a_worktree_is_kept_under_the_listed_path()
    {
        _ = _world.Runner.When("rev-parse --show-toplevel", request => new CommandResult(0, string.Equals(request.Cwd, "/link/lane", StringComparison.Ordinal) ? Lane + "\n" : "/nowhere\n", string.Empty, TimedOut: false));

        var result = await Run(Main + Tree(Lane), new KeepWorktreeRequest("/link/lane", "shots queued"));

        Assert.True(result.IsSuccess);
        Assert.Equal(Lane, result.Value.Path);
        Assert.Equal(["git worktree lock --reason shots queued " + Lane], LockCalls());
    }

    // #5353: git itself can't name the top level of a tree whose directory is gone, so the link is followed without git.
    [Fact, Trait("Lane", "unit")]
    public async Task A_path_through_a_linked_directory_is_kept_when_git_can_not_resolve_it()
    {
        _world.WorktreeFiles.Link("/short", "/work/.claude/worktrees");

        var result = await Run(Main + Tree(Lane), new KeepWorktreeRequest("/short/lane", "shots queued"));

        Assert.True(result.IsSuccess, result.IsError ? result.Error.Message : string.Empty);
        Assert.Equal(Lane, result.Value.Path);
        Assert.Equal(["git worktree lock --reason shots queued " + Lane], LockCalls());
    }

    // The directory "moved" was replaced by a link to the lane's tree; git still lists both. Each path means its own tree.
    private const string Moved = "/work/.claude/worktrees/moved";

    [Fact, Trait("Lane", "unit")]
    public async Task Keep_locks_the_tree_it_names_when_another_listed_tree_is_a_link_to_it()
    {
        _world.WorktreeFiles.Link(Moved, Lane);

        var result = await Run(Main + Tree(Moved) + Tree(Lane), new KeepWorktreeRequest(Lane, "shots queued"));

        Assert.True(result.IsSuccess, result.IsError ? result.Error.Message : string.Empty);
        Assert.Equal(["git worktree lock --reason shots queued " + Lane], LockCalls());
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Release_unlocks_the_tree_it_names_when_another_listed_tree_is_a_link_to_it()
    {
        _world.WorktreeFiles.Link(Moved, Lane);

        var result = await Run(Main + Tree(Moved) + Tree(Lane, locked: "shots queued"), new KeepWorktreeRequest(Lane, Release: true));

        Assert.True(result.IsSuccess, result.IsError ? result.Error.Message : string.Empty);
        Assert.Equal(["git worktree unlock " + Lane], LockCalls());
    }

    [Fact, Trait("Lane", "unit")]
    public Task A_link_that_leads_to_two_listed_trees_is_refused()
    {
        _world.WorktreeFiles.Link(Moved, Lane);
        _world.WorktreeFiles.Link("/short", Lane);

        return AssertRefused(Main + Tree(Moved) + Tree(Lane), "/short", "leads to 2 worktrees");
    }

    [Fact, Trait("Lane", "unit")]
    public Task A_path_that_is_no_worktree_of_the_team_repo_is_refused() => AssertRefused(Main + Tree(Lane), "/work/.claude/worktrees/other", "not a worktree of /work");

    [Fact, Trait("Lane", "unit")]
    public Task The_main_worktree_is_refused() => AssertRefused(Main + Tree(Lane), "/work", "main worktree");

    [Fact, Trait("Lane", "unit")]
    public async Task The_shared_checkout_is_refused_when_it_is_a_linked_worktree()
    {
        _ = _world.Runner.When("worktree list --porcelain", "worktree /bare\nHEAD aaaaaaa\nbranch refs/heads/main\n" + Tree("/work")).When("worktree lock", string.Empty);
        _ = await _world.Config.Save(new TeamConfig("t1", "/work", ["meta", "api"], "meta"), CancellationToken.None);

        var result = await Service().Handle(new KeepWorktreeRequest("/work", "shots queued"), CancellationToken.None);

        Assert.Equal(MetaErrors.WorktreeNotKeepable.Code, result.Error.Code);
        Assert.Contains("shared checkout", result.Error.Message, StringComparison.Ordinal);
        Assert.Empty(LockCalls());
    }

    [Fact, Trait("Lane", "unit")]
    public Task A_gate_tree_is_refused() => AssertRefused(Main + Tree(GateTree), GateTree, "gate tree");

    [Fact, Trait("Lane", "unit")]
    public Task A_tree_outside_the_allowed_roots_is_refused() => AssertRefused(Main + Tree(Elsewhere), Elsewhere, "outside the allowed worktree roots");

    [Fact, Trait("Lane", "unit")]
    public async Task Release_refuses_the_same_paths_as_keep()
    {
        var result = await Run(Main + Tree(Elsewhere, locked: "on a usb disk"), new KeepWorktreeRequest(Elsewhere, Release: true));

        Assert.Equal(MetaErrors.WorktreeNotKeepable.Code, result.Error.Code);
        Assert.Empty(LockCalls());
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_lock_git_refuses_is_an_error()
    {
        _ = _world.Runner.When("worktree lock", string.Empty, exitCode: 1);

        var result = await Run(Main + Tree(Lane), new KeepWorktreeRequest(Lane, "shots queued"));

        Assert.True(result.IsError);
        Assert.Equal(MetaErrors.CommandFailed.Code, result.Error.Code);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_first_lock_git_refuses_says_nothing_about_an_old_lock()
    {
        _ = _world.Runner.When("worktree lock", string.Empty, exitCode: 1);

        var result = await Run(Main + Tree(Lane), new KeepWorktreeRequest(Lane, "shots queued"));

        Assert.DoesNotContain("old lock", result.Error.Message, StringComparison.Ordinal);
    }

    // qa on #4673: the reason is replaced by unlock, then lock. A failed new lock left the tree with no lock, and a sweep could take it.
    [Fact, Trait("Lane", "unit")]
    public async Task A_relock_git_refuses_puts_the_old_reason_back_and_is_still_the_failure()
    {
        _ = _world.Runner.When("worktree lock --reason shots queued", string.Empty, exitCode: 1);

        var result = await Run(Main + Tree(Lane, locked: "old job"), new KeepWorktreeRequest(Lane, "shots queued"));

        Assert.True(result.IsError);
        Assert.Equal(MetaErrors.CommandFailed.Code, result.Error.Code);
        Assert.Contains("failed: worktree lock --reason shots queued", result.Error.Message, StringComparison.Ordinal);
        Assert.EndsWith("(the old keep is back)", result.Error.Message, StringComparison.Ordinal);
        Assert.Equal(["git worktree unlock " + Lane, "git worktree lock --reason shots queued " + Lane, "git worktree lock --reason old job " + Lane], LockCalls());
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_relock_git_refuses_puts_a_lock_with_no_reason_back_with_no_reason()
    {
        _ = _world.Runner.When("worktree lock --reason shots queued", string.Empty, exitCode: 1);

        var result = await Run(Main + Tree(Lane, locked: string.Empty), new KeepWorktreeRequest(Lane, "shots queued"));

        Assert.True(result.IsError);
        Assert.EndsWith("(the old keep is back)", result.Error.Message, StringComparison.Ordinal);
        Assert.Equal(["git worktree unlock " + Lane, "git worktree lock --reason shots queued " + Lane, "git worktree lock " + Lane], LockCalls());
    }

    [Fact, Trait("Lane", "unit")]
    public async Task When_the_old_lock_can_not_be_put_back_either_the_text_says_the_tree_is_unlocked_and_what_to_run()
    {
        _ = _world.Runner.When("worktree lock", string.Empty, exitCode: 1);

        var result = await Run(Main + Tree(Lane, locked: "old job"), new KeepWorktreeRequest(Lane, "shots queued"));

        Assert.True(result.IsError);
        Assert.Equal(MetaErrors.CommandFailed.Code, result.Error.Code);
        Assert.Contains("the tree is unlocked now", result.Error.Message, StringComparison.Ordinal);
        Assert.Contains("aw-meta worktree-keep " + Lane + " --reason", result.Error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("the old keep is back", result.Error.Message, StringComparison.Ordinal);
        Assert.Equal(["git worktree unlock " + Lane, "git worktree lock --reason shots queued " + Lane, "git worktree lock --reason old job " + Lane], LockCalls());
    }

    // Issue 4604: the put-back's own git error was dropped, so the text gave no cause for the tree being unlocked.
    [Fact, Trait("Lane", "unit")]
    public async Task When_the_old_lock_can_not_be_put_back_either_the_text_holds_both_git_errors()
    {
        _ = _world.Runner
            .When("worktree lock --reason shots queued", _ => new CommandResult(1, string.Empty, "fatal: the new lock was refused\n", TimedOut: false))
            .When("worktree lock --reason old job", _ => new CommandResult(1, string.Empty, "fatal: the put-back was refused\n", TimedOut: false));

        var result = await Run(Main + Tree(Lane, locked: "old job"), new KeepWorktreeRequest(Lane, "shots queued"));

        Assert.True(result.IsError);
        Assert.Equal(MetaErrors.CommandFailed.Code, result.Error.Code);
        Assert.Contains("fatal: the new lock was refused", result.Error.Message, StringComparison.Ordinal);
        Assert.Contains("fatal: the put-back was refused", result.Error.Message, StringComparison.Ordinal);
        Assert.Contains("the tree is unlocked now", result.Error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain('\n', result.Error.Message);
        Assert.True(
            result.Error.Message.IndexOf("the new lock was refused", StringComparison.Ordinal) < result.Error.Message.IndexOf("the put-back was refused", StringComparison.Ordinal),
            result.Error.Message);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task An_unlock_git_refuses_before_a_relock_is_an_error_and_no_lock_is_tried()
    {
        _ = _world.Runner.When("worktree unlock", string.Empty, exitCode: 1);

        var result = await Run(Main + Tree(Lane, locked: "old job"), new KeepWorktreeRequest(Lane, "shots queued"));

        Assert.True(result.IsError);
        Assert.Equal(MetaErrors.CommandFailed.Code, result.Error.Code);
        Assert.Equal(["git worktree unlock " + Lane], LockCalls());
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_lock_with_no_reason_is_replaced()
    {
        var result = await Run(Main + Tree(Lane, locked: string.Empty), new KeepWorktreeRequest(Lane, "shots queued"));

        Assert.Equal(new KeepWorktreeResponse(Lane, Kept: true, "shots queued", WasKept: true, PreviousReason: null), result.Value);
        Assert.Equal(["git worktree unlock " + Lane, "git worktree lock --reason shots queued " + Lane], LockCalls());
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_quoted_reason_that_equals_the_typed_one_is_unchanged()
    {
        var result = await Run(Main + Tree(Lane, locked: @"""k\303\244se \""shots\"""""), new KeepWorktreeRequest(Lane, "k\u00e4se \"shots\""));

        Assert.Equal("k\u00e4se \"shots\"", result.Value.PreviousReason);
        Assert.Empty(LockCalls());
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Without_a_team_config_nothing_is_run()
    {
        var result = await Service().Handle(new KeepWorktreeRequest(Lane, "shots queued"), CancellationToken.None);

        Assert.Equal(MetaErrors.NoTeamConfig.Code, result.Error.Code);
        Assert.Empty(_world.Runner.Lines);
    }
}
