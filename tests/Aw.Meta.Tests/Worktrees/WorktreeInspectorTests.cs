using System.Globalization;
using Aw.Meta.Core;
using Aw.Meta.Core.Commands;
using Aw.Meta.Core.Config;
using Aw.Meta.Core.Ports;
using Aw.Meta.Core.Worktrees;
using Aw.Meta.Testing;

namespace Aw.Meta.Tests.Worktrees;

/// <summary>The inspector over a scripted git and gh and a fake process scan: the facts that no real-git test can set up cheaply.</summary>
public sealed class WorktreeInspectorTests
{
    private const string Gate = "/state/meta/gates/7/tree";
    private readonly MetaWorld _world = new();

    private static TeamConfig Team() => new("t", "/work", ["api"], "meta");

    // A repo with the main worktree and one gate tree; pull request 7 in the given state; the gate tree's HEAD has `notInMain` commits main lacks.
    private void Script(string state = "MERGED", int notInMain = 0, string committer = "someone@example.com")
    {
        _ = _world.Runner
            .When("git fetch", string.Empty)
            .When("rev-parse --verify --quiet origin/main", "mainsha\n")
            .When("worktree list --porcelain", "worktree /work\nHEAD aaaaaaa\nbranch refs/heads/main\n\nworktree " + Gate + "\nHEAD bbbbbbb\ndetached\n")
            .When("gh pr list", "[{\"number\":7,\"state\":\"" + state + "\",\"headRefName\":\"feat\",\"headRefOid\":\"ccccccc\"}]")
            .When("--not origin/main", notInMain.ToString(CultureInfo.InvariantCulture) + "\n")
            .When("--not --remotes", "0\n")
            .When("status --porcelain", string.Empty)
            .When("rev-parse --show-toplevel", _ => new CommandResult(0, Gate + "\n", string.Empty, TimedOut: false))
            .When("log -1 --format=%ce", committer + "\n");
    }

    private async Task<WorktreeReport> GateTreeReport()
    {
        var result = await _world.Inspector.Inspect(Team(), WorktreeScope.All, fetch: true, onlyPath: null, CancellationToken.None);
        Assert.True(result.IsSuccess, result.IsError ? result.Error.Message : string.Empty);
        return Assert.Single(result.Value, w => w.Path == Gate);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_gate_tree_of_a_merged_pull_request_is_removable()
    {
        Script();

        var report = await GateTreeReport();

        Assert.Equal((WorktreeDecision.Removable, 7), (report.Decision, report.Pr));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_gate_tree_is_kept_while_a_gate_run_of_its_pull_request_is_running()
    {
        Script();
        _world.Locations.Add(new ProcessLocation(500, "/usr/bin/aw-meta gate-run 7 dotnet", ["/elsewhere"]));

        var report = await GateTreeReport();

        Assert.Equal(WorktreeDecision.Kept, report.Decision);
        Assert.Contains(report.Reasons, r => r.Contains("running", StringComparison.Ordinal));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task The_command_that_asked_for_the_sweep_and_its_ancestors_do_not_count_as_a_running_gate()
    {
        Script();
        _world.Locations.Add(new ProcessLocation(500, "bash -c aw-meta merge-run 7", ["/elsewhere"], IsInvoker: true));

        Assert.Equal(WorktreeDecision.Removable, (await GateTreeReport()).Decision);
    }

    // #1993: a Claude Code Bash call runs as `bash -c '... aw-meta gate-run N ...'`; that shell, or any process forked from it, carries the
    // verb and the number in its command line without being a gate run. Only aw-meta itself, with the verb and N as its first arguments, counts.
    [Theory, Trait("Lane", "unit")]
    [InlineData("/bin/bash -c source /home/u/.claude/shell-snapshots/s.sh 2>/dev/null || true && eval 'cd /work; aw-meta gate-run 7 repo bash-scripts 2>&1 | grep -vE \"^  PASS\"' < /dev/null && pwd -P >| /tmp/c-cwd")]
    [InlineData("bash -c aw-meta merge-check 7 | tail -1 && aw-meta merge-run 7 | grep -E ^MERGED")]
    [InlineData("grep -E gate-run 7")]
    [InlineData("tail -f /state/logs/merge-run 7")]
    public async Task A_process_that_only_mentions_a_gate_verb_is_not_a_running_gate(string command)
    {
        Script();
        _world.Locations.Add(new ProcessLocation(500, command, ["/elsewhere"]));

        Assert.Equal(WorktreeDecision.Removable, (await GateTreeReport()).Decision);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("aw-meta gate-run 7 repo bash-scripts")]
    [InlineData("/home/u/.agentic-workflow/bin/aw-meta gate-rerun #7")]
    [InlineData("/work/src/Meta/Aw.Meta.Host/bin/Debug/net10.0/aw-meta merge-run 7")]
    public async Task Aw_meta_running_a_gate_verb_for_the_pull_request_keeps_its_gate_tree(string command)
    {
        Script();
        _world.Locations.Add(new ProcessLocation(500, command, ["/elsewhere"]));

        Assert.Equal(WorktreeDecision.Kept, (await GateTreeReport()).Decision);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_gate_tree_whose_head_is_the_gates_own_merge_commit_is_removable_once_its_pull_request_closed()
    {
        Script(state: "CLOSED", notInMain: 3, committer: "aw-meta@localhost");

        Assert.Equal(WorktreeDecision.Removable, (await GateTreeReport()).Decision);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_gate_tree_with_commits_that_are_not_the_gates_own_is_kept()
    {
        Script(state: "CLOSED", notInMain: 3);

        Assert.Equal(WorktreeDecision.Kept, (await GateTreeReport()).Decision);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_file_open_inside_a_worktree_keeps_it()
    {
        Script();
        _world.Locations.Add(new ProcessLocation(600, "nvim notes.md", ["/elsewhere", Gate + "/notes.md"]));

        var report = await GateTreeReport();

        Assert.Equal(WorktreeDecision.Kept, report.Decision);
        Assert.Contains(report.Reasons, r => r.Contains("600", StringComparison.Ordinal));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task The_process_scan_is_asked_about_every_listed_worktree_by_name_and_by_resolved_path()
    {
        Script();
        _world.WorktreeFiles.Link("/work", "/private/work");

        _ = await _world.Inspector.Inspect(Team(), WorktreeScope.All, fetch: true, onlyPath: null, CancellationToken.None);

        Assert.Equal(["/private/work", Gate, "/work"], [.. _world.Locations.Asked.Order(StringComparer.Ordinal)]);
    }

    // On a disk that ignores case, git's worktree list keeps the spelling `worktree add` was given; --show-toplevel and lsof say the disk's.
    [Fact, Trait("Lane", "unit")]
    public async Task A_process_under_the_toplevel_keeps_a_tree_the_worktree_list_spells_with_other_letter_case()
    {
        var onDisk = "/state/meta/Gates/7/tree";
        _ = _world.Runner.When("rev-parse --show-toplevel", onDisk + "\n");
        Script();
        _world.Locations.Add(new ProcessLocation(600, "nvim", [onDisk + "/notes.md"]));

        var report = await GateTreeReport();

        Assert.Equal(WorktreeDecision.Kept, report.Decision);
        Assert.Contains(report.Reasons, r => r.Contains("600", StringComparison.Ordinal));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_tree_the_scan_can_not_tell_about_is_kept_though_nothing_is_seen_in_it()
    {
        Script();
        _world.Locations.Tells = directory => directory != Gate;

        var report = await GateTreeReport();

        Assert.Equal(WorktreeDecision.Kept, report.Decision);
        Assert.Contains(report.Reasons, r => r.Contains("can't be matched", StringComparison.Ordinal));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task The_check_of_one_tree_asks_git_for_the_directory_of_that_tree_only()
    {
        Script();

        _ = await _world.Inspector.Inspect(Team(), WorktreeScope.All, fetch: true, onlyPath: Gate, CancellationToken.None);

        _ = Assert.Single(_world.Runner.Lines, line => line.Contains("rev-parse --show-toplevel", StringComparison.Ordinal));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task The_main_worktree_and_the_shared_checkout_are_never_removable()
    {
        Script();

        var result = await _world.Inspector.Inspect(Team(), WorktreeScope.All, fetch: true, onlyPath: null, CancellationToken.None);

        var main = Assert.Single(result.Value, w => w.Path == "/work");
        Assert.Equal(WorktreeDecision.Kept, main.Decision);
        Assert.Contains(main.Reasons, r => r.Contains("shared checkout", StringComparison.Ordinal));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task When_the_fetch_or_the_process_scan_fails_nothing_is_judged()
    {
        _ = _world.Runner.When("git fetch", string.Empty, exitCode: 1);
        var fetchFailed = await _world.Inspector.Inspect(Team(), WorktreeScope.All, fetch: true, onlyPath: null, CancellationToken.None);

        var scan = new MetaWorld();
        scan.Locations.Failure = MetaErrors.HostUnreadable.With("no /proc");
        _ = scan.Runner.When("git fetch", string.Empty).When("rev-parse --verify --quiet origin/main", "m\n").When("worktree list --porcelain", "worktree /work\nHEAD a\nbranch refs/heads/main\n").When("gh pr list", "[]");
        var scanFailed = await scan.Inspector.Inspect(Team(), WorktreeScope.All, fetch: true, onlyPath: null, CancellationToken.None);

        Assert.Equal(MetaErrors.CommandFailed.Code, fetchFailed.Error.Code);
        Assert.Equal(MetaErrors.HostUnreadable.Code, scanFailed.Error.Code);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_worktree_git_cannot_read_is_kept_with_the_reason_not_dropped()
    {
        var broken = new MetaWorld();
        _ = broken.Runner.When("git fetch", string.Empty).When("rev-parse --verify --quiet origin/main", "m\n").When("worktree list --porcelain", "worktree /work\nHEAD a\nbranch refs/heads/main\n\nworktree /wt/x\nHEAD b\nbranch refs/heads/x\n").When("gh pr list", "[]")
            .When("--not", "0\n").When("status --porcelain", string.Empty, exitCode: 128);

        var result = await broken.Inspector.Inspect(Team(), WorktreeScope.All, fetch: true, onlyPath: null, CancellationToken.None);

        var unreadable = Assert.Single(result.Value, w => w.Path == "/wt/x");
        Assert.Equal(WorktreeDecision.Kept, unreadable.Decision);
        Assert.Contains(unreadable.Reasons, r => r.Contains("could not inspect", StringComparison.Ordinal));
    }

    private const string Lane = "/work/.claude/worktrees/lane";

    // The shared checkout plus one branch worktree "feat" (HEAD bbbbbbb, `notInMain` commits main lacks: a squash merge leaves some) of pull
    // request 7 (merged at head `prHead`), clean and idle.
    private void ScriptBranch(string prHead = "bbbbbbb", int notInMain = 0)
    {
        _ = _world.Runner
            .When("git fetch", string.Empty)
            .When("rev-parse --verify --quiet origin/main", "mainsha\n")
            .When("worktree list --porcelain", "worktree /work\nHEAD aaaaaaa\nbranch refs/heads/main\n\nworktree " + Lane + "\nHEAD bbbbbbb\nbranch refs/heads/feat\n")
            .When("gh pr list", "[{\"number\":7,\"state\":\"MERGED\",\"headRefName\":\"feat\",\"headRefOid\":\"" + prHead + "\",\"mergedAt\":\"" + A.At(5).ToString("O", CultureInfo.InvariantCulture) + "\"}]")
            .When("--not origin/main", notInMain.ToString(CultureInfo.InvariantCulture) + "\n")
            .When("--not --remotes", "0\n")
            .When("status --porcelain", string.Empty)
            .When("rev-parse --show-toplevel", _ => new CommandResult(0, Lane + "\n", string.Empty, TimedOut: false));
    }

    private async Task<WorktreeReport> LaneReport()
    {
        var result = await _world.Inspector.Inspect(Team(), WorktreeScope.All, fetch: true, onlyPath: null, CancellationToken.None);
        Assert.True(result.IsSuccess, result.IsError ? result.Error.Message : string.Empty);
        return Assert.Single(result.Value, w => w.Path == Lane);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_tree_changed_after_the_last_sweep_started_is_kept()
    {
        ScriptBranch();
        _ = await _world.Values.Set(KvKeys.WorktreesSweepStart, A.At(10).ToString("O", CultureInfo.InvariantCulture), CancellationToken.None);
        _world.WorktreeFiles.Touch(Lane, A.At(11));

        var report = await LaneReport();

        Assert.Equal(WorktreeDecision.Kept, report.Decision);
        Assert.Contains(report.Reasons, r => r.Contains("changed since the last full sweep", StringComparison.Ordinal));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_tree_untouched_since_the_last_sweep_started_is_removable()
    {
        ScriptBranch();
        _ = await _world.Values.Set(KvKeys.WorktreesSweepStart, A.At(10).ToString("O", CultureInfo.InvariantCulture), CancellationToken.None);
        _world.WorktreeFiles.Touch(Lane, A.At(9));

        Assert.Equal(WorktreeDecision.Removable, (await LaneReport()).Decision);
    }

    // Ideas' review of #2847: a refused worktree root ("trees" is inside the repo /work) is left out, and the default roots still count.
    [Fact, Trait("Lane", "unit")]
    public async Task A_refused_worktree_root_is_skipped_and_the_default_roots_still_count()
    {
        ScriptBranch();
        _ = await _world.Values.Set(KvKeys.WorktreesSweepStart, A.At(10).ToString("O", CultureInfo.InvariantCulture), CancellationToken.None);
        _world.WorktreeFiles.Touch(Lane, A.At(9));
        _world.WorktreeFiles.ConfigureRoot("/work", "trees");

        Assert.Equal(WorktreeDecision.Removable, (await LaneReport()).Decision);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Without_a_recorded_sweep_the_change_trigger_has_nothing_to_compare_with()
    {
        ScriptBranch();
        _world.WorktreeFiles.Touch(Lane, A.At(1));

        Assert.Equal(WorktreeDecision.Removable, (await LaneReport()).Decision);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_gate_tree_changed_after_the_last_sweep_is_still_removable()
    {
        Script();
        _ = await _world.Values.Set(KvKeys.WorktreesSweepStart, A.At(10).ToString("O", CultureInfo.InvariantCulture), CancellationToken.None);
        _world.WorktreeFiles.Touch(Gate, A.At(11));

        Assert.Equal(WorktreeDecision.Removable, (await GateTreeReport()).Decision);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_tree_whose_files_cannot_be_read_is_kept_unjudged()
    {
        ScriptBranch();
        _ = await _world.Values.Set(KvKeys.WorktreesSweepStart, A.At(10).ToString("O", CultureInfo.InvariantCulture), CancellationToken.None);
        _world.WorktreeFiles.Failure = MetaErrors.HostUnreadable.With("denied");

        var report = await LaneReport();

        Assert.Equal(WorktreeDecision.Kept, report.Decision);
        Assert.Contains(report.Reasons, r => r.Contains("could not inspect", StringComparison.Ordinal));
    }

    // Ideas' review of #2740: a tree that never pulled the last push to its branch (pushed from another tree, GitHub's "update branch")
    // is behind the merged head, not past it, so it holds no new work.
    [Fact, Trait("Lane", "unit")]
    public async Task A_tree_behind_its_merged_pull_requests_head_is_removable()
    {
        ScriptBranch(prHead: "ccccccc", notInMain: 3);
        _world.WorktreeFiles.Touch(Lane, A.At(1));
        _ = _world.Runner.When("rev-list --count ccccccc..bbbbbbb", "0\n");

        Assert.Equal(WorktreeDecision.Removable, (await LaneReport()).Decision);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_tree_with_commits_after_its_merged_pull_requests_head_is_kept()
    {
        ScriptBranch(prHead: "ccccccc", notInMain: 3);
        _world.WorktreeFiles.Touch(Lane, A.At(1));
        _ = _world.Runner.When("rev-list --count ccccccc..bbbbbbb", "2\n");

        var report = await LaneReport();

        Assert.Equal(WorktreeDecision.Kept, report.Decision);
        Assert.Contains("HEAD bbbbbbb is not PR #7's head ccccccc (commits after it merged)", report.Reasons, StringComparer.Ordinal);
    }

    // The merged head is not a local object (the fetch didn't bring it), so git can't count: keep the tree.
    [Fact, Trait("Lane", "unit")]
    public async Task A_tree_whose_merged_pull_request_head_git_cannot_find_is_kept()
    {
        ScriptBranch(prHead: "ccccccc", notInMain: 3);
        _world.WorktreeFiles.Touch(Lane, A.At(1));
        _ = _world.Runner.When("rev-list --count ccccccc..bbbbbbb", exitCode: 128);

        var report = await LaneReport();

        Assert.Equal(WorktreeDecision.Kept, report.Decision);
        Assert.Contains("HEAD bbbbbbb is not PR #7's head ccccccc (commits after it merged)", report.Reasons, StringComparer.Ordinal);
    }
}
