using System.Text.Json.Nodes;
using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Worktrees;
using Aw.Sindri.Infrastructure.Launch;
using Aw.Sindri.Infrastructure.Worktrees;
using Aw.Sindri.Tests.Ledger;
using Aw.Sindri.Tests.Workflow.Effects;
using Aw.Sindri.Tests.Worktrees;

namespace Aw.Sindri.Tests.Launch;

/// <summary>
/// The clove adapter against a stub clove (a script that logs its argv and makes a plain git worktree where it is told): the flags it passes, the clone it accepts, and the removes it refuses
/// before clove is ever asked (SND-WT-004 for a dirty or unpushed clone).
/// </summary>
[Lane(TestLane.Integration)]
[System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
public sealed class CloveWorktreesTests : IAsyncLifetime
{
    private readonly TempHome _temp = new();
    private TempGitRepo _repo = null!;
    private string _log = null!;
    private string _stub = null!;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        _repo = await TempGitRepo.Create();
        _ = Directory.CreateDirectory(_temp.Path);
        _log = Path.Combine(_temp.Path, "clove.log");
        _stub = Path.Combine(_temp.Path, "clove");
        _ = ExecutableScript.Write(_stub, Stub(_log, moveTo: null), "/usr/bin/env bash");
    }

    public ValueTask DisposeAsync()
    {
        _repo.Dispose();
        _temp.Dispose();
        return ValueTask.CompletedTask;
    }

    // The stub's body (ExecutableScript.Write adds the bash shebang): 'new' makes a git worktree at --path (or at moveTo, to fake clove choosing its own folder) on the branch after '--' at --base and prints {"path":...}; 'remove' only logs.
    private static string Stub(string log, string? moveTo)
    {
        string[] lines =
        [
            $"printf '%s\\n' \"$*\" >> '{log}'",
            "dir=$2; shift 2",
            "verb=$1; shift",
            "if [ \"$verb\" = new ]; then",
            "  path= base= branch=",
            "  while [ $# -gt 0 ]; do case \"$1\" in --path) path=$2; shift 2;; --base) base=$2; shift 2;; --) branch=$2; shift 2;; *) shift;; esac; done",
            "  target=" + (moveTo is null ? "$path" : "'" + moveTo + "'"),
            "  GIT_CONFIG_GLOBAL=/dev/null GIT_CONFIG_NOSYSTEM=1 git -C \"$dir\" worktree add -q -b \"$branch\" \"$target\" \"$base\" >&2 || exit 1",
            "  printf '{\"path\":\"%s\",\"branch\":\"%s\"}\\n' \"$target\" \"$branch\"",
            "fi",
            "exit 0",
            string.Empty,
        ];
        return string.Join('\n', lines);
    }

    private CloveWorktrees Clove() => new(new GitWorktrees(), _stub);

    private async Task<string> Head() => await _repo.Git("rev-parse", "HEAD");

    [Fact]
    public async Task Create_runs_clove_new_offline_without_setup_at_the_callers_path_and_branch()
    {
        var path = Path.Combine(_temp.Path, "web.clove", "feat-x");

        var made = await Clove().Create(new WorktreeRequest(_repo.Path, await Head(), "feat/x", path), Token);

        Assert.True(made.IsSuccess, made.IsError ? made.Error.Message : null);
        Assert.Equal(path, made.Value.Path);
        var line = (await File.ReadAllLinesAsync(_log, Token)).Single();
        Assert.StartsWith($"-C {_repo.Path} new --no-fetch --no-cd --no-setup --json --path {path} --base {await Head()} -- feat/x", line, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_clone_clove_put_elsewhere_is_SND_WT_002_and_left_as_it_is()
    {
        var elsewhere = Path.Combine(_temp.Path, "clove-root", "feat-x");
        _ = ExecutableScript.Write(_stub, Stub(_log, elsewhere), "/usr/bin/env bash");

        var made = await Clove().Create(new WorktreeRequest(_repo.Path, await Head(), "feat/x", Path.Combine(_temp.Path, "asked", "feat-x")), Token);

        Assert.Equal(SindriErrors.WorktreeConflict.Code, made.Error.Code);
        Assert.True(Directory.Exists(elsewhere));
    }

    [Fact]
    public async Task A_bad_request_never_reaches_clove()
    {
        var made = await Clove().Create(new WorktreeRequest(_repo.Path, "main", "feat/x", Path.Combine(_temp.Path, "x")), Token);

        Assert.Equal(SindriErrors.WorktreeInvalid.Code, made.Error.Code);
        Assert.False(File.Exists(_log));
    }

    [Fact]
    public async Task A_dirty_clone_is_SND_WT_004_and_clove_is_not_asked_to_remove_it()
    {
        var path = await Made("dirty");
        await File.WriteAllTextAsync(Path.Combine(path, "new.txt"), "x", Token);

        var removed = await Clove().Remove(path, Token);

        Assert.Equal(SindriErrors.WorktreeDirty.Code, removed.Error.Code);
        Assert.DoesNotContain(await File.ReadAllLinesAsync(_log, Token), l => l.Contains(" remove ", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_clone_with_a_bisect_under_way_stays_and_clove_is_not_asked_to_remove_it()
    {
        var path = await Made("bisecting");
        await TempGitRepo.GitIn(path, "bisect", "start");

        var removed = await Clove().Remove(path, Token);

        Assert.Equal(SindriErrors.WorktreeInUse.Code, removed.Error.Code);
        Assert.DoesNotContain(await File.ReadAllLinesAsync(_log, Token), l => l.Contains(" remove ", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_conflicted_clone_is_SND_WT_004_and_names_the_operation_too()
    {
        var path = await Made("conflicted");
        await File.WriteAllTextAsync(Path.Combine(path, "new.txt"), "x", Token);
        var side = await _repo.Git("-c", "user.email=t@example.invalid", "-c", "user.name=t", "commit-tree", "HEAD^{tree}", "-p", "HEAD", "-m", "side");
        await TempGitRepo.GitIn(path, [.. IsolatedGit.NoHooks, "-c", "user.email=t@example.invalid", "-c", "user.name=t", "merge", "-q", "--no-ff", "--no-commit", "-s", "ours", side]);

        var removed = await Clove().Remove(path, Token);

        Assert.Equal(SindriErrors.WorktreeDirty.Code, removed.Error.Code);
        Assert.Contains("a merge is under way", removed.Error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Remove_runs_no_fsmonitor_program_the_clones_config_names()
    {
        var path = await Made("watched");
        var marker = await FsmonitorMarker.Set(_repo, _temp.Path);

        _ = await Clove().Remove(path, Token);

        Assert.False(File.Exists(marker), "the clone's fsmonitor program ran");
    }

    [Fact]
    public async Task A_clone_with_unpushed_commits_is_SND_WT_004()
    {
        var path = await Made("ahead");
        await TempGitRepo.GitIn(path, [.. IsolatedGit.NoHooks, "-c", "user.email=t@example.invalid", "-c", "user.name=t", "commit", "-q", "--allow-empty", "-m", "local only"]);

        var removed = await Clove().Remove(path, Token);

        Assert.Equal(SindriErrors.WorktreeDirty.Code, removed.Error.Code);
        Assert.Contains("no remote branch holds", removed.Error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_clean_squash_merged_clone_is_removed_when_allowUnpushed_is_true_and_a_dirty_one_still_refuses()
    {
        var clean = await Made("squash-clean");
        await TempGitRepo.GitIn(clean, [.. IsolatedGit.NoHooks, "-c", "user.email=t@example.invalid", "-c", "user.name=t", "commit", "-q", "--allow-empty", "-m", "squash merged locally"]);

        var removed = await Clove().Remove(clean, allowUnpushed: true, Token);

        Assert.True(removed.IsSuccess, removed.IsError ? removed.Error.Message : null);
        Assert.Contains($"-C {clean} remove --keep-branch --keep-forks --json -- {clean}", await File.ReadAllLinesAsync(_log, Token), StringComparer.Ordinal);

        var dirty = await Made("squash-dirty");
        await File.WriteAllTextAsync(Path.Combine(dirty, "untracked.txt"), "x", Token);

        var kept = await Clove().Remove(dirty, allowUnpushed: true, Token);

        Assert.Equal(SindriErrors.WorktreeDirty.Code, kept.Error.Code);
    }

    [Fact]
    public async Task LaunchWorktrees_passes_allowUnpushed_through_to_clove_for_clean_squash_merged_clones()
    {
        var clean = await Made("launch-squash-clean");
        await TempGitRepo.GitIn(clean, [.. IsolatedGit.NoHooks, "-c", "user.email=t@example.invalid", "-c", "user.name=t", "commit", "-q", "--allow-empty", "-m", "squash merged locally"]);
        var launch = new LaunchWorktrees(
            new GitWorktrees(),
            Clove(),
            static _ => ValueTask.FromResult<WorktreeSettings?>(new WorktreeSettings(Strategy: "clove")),
            static _ => null);

        var removed = await launch.Remove(clean, allowUnpushed: true, Token);

        Assert.True(removed.IsSuccess, removed.IsError ? removed.Error.Message : null);
        Assert.Contains($"-C {clean} remove --keep-branch --keep-forks --json -- {clean}", await File.ReadAllLinesAsync(_log, Token), StringComparer.Ordinal);
    }

    [Fact]
    public async Task A_clean_pushed_clone_is_removed_keeping_its_branch_and_forks()
    {
        var path = await Made("clean");
        _ = await _repo.Git("update-ref", "refs/remotes/origin/main", "HEAD");   // why: the base is on a remote, so nothing in the clone is unpushed

        var removed = await Clove().Remove(path, Token);

        Assert.True(removed.IsSuccess, removed.IsError ? removed.Error.Message : null);
        Assert.Contains($"-C {path} remove --keep-branch --keep-forks --json -- {path}", await File.ReadAllLinesAsync(_log, Token), StringComparer.Ordinal);
    }

    [Fact]
    public async Task A_clone_with_an_untracked_file_the_config_hides_is_kept()
    {
        var path = await Made("hidden");
        _ = await _repo.Git("update-ref", "refs/remotes/origin/main", "HEAD");
        _ = await _repo.Git("config", "status.showUntrackedFiles", "no");
        await File.WriteAllTextAsync(Path.Combine(path, "unsaved.txt"), "x", Token);

        var removed = await Clove().Remove(path, Token);

        Assert.True(removed.IsError, "clove was asked to remove a clone with an untracked file");
        Assert.Equal(SindriErrors.WorktreeDirty.Code, removed.Error.Code);
    }

    [Fact]
    public async Task A_clone_that_is_gone_is_removed()
    {
        var removed = await Clove().Remove(Path.Combine(_temp.Path, "never-made"), Token);

        Assert.True(removed.IsSuccess);
    }

    [Fact]
    public async Task Remove_untrusts_the_removed_clone_in_claude_and_antigravity_configs()
    {
        var path = await Made("untrust-clove");
        _ = await _repo.Git("update-ref", "refs/remotes/origin/main", "HEAD");
        var claudeConfig = Path.Combine(_temp.Path, ".claude.json");
        var agyConfig = Path.Combine(_temp.Path, ".gemini", "antigravity-cli", "settings.json");
        var trust = new CompositeAgentTrust(new ClaudeCodeTrust(claudeConfig), new AntigravityTrust(agyConfig));
        Assert.True((await trust.Trust(path, Token)).IsSuccess);

        var removed = await new CloveWorktrees(new GitWorktrees(trust), _stub, trust).Remove(path, Token);

        Assert.True(removed.IsSuccess, removed.IsError ? removed.Error.Message : null);
        var claude = (JsonObject)JsonNode.Parse(await File.ReadAllTextAsync(claudeConfig, Token))!;
        var agy = (JsonObject)JsonNode.Parse(await File.ReadAllTextAsync(agyConfig, Token))!;
        Assert.Null(claude["projects"]?[path.TrimEnd('/')]);
        Assert.DoesNotContain(path.TrimEnd('/'), (agy["trustedWorkspaces"] as JsonArray ?? []).Select(static n => n?.GetValue<string>()), StringComparer.Ordinal);
    }

    [Fact]
    public async Task GitWorktrees_remove_untrusts_the_removed_worktree_in_antigravity_settings()
    {
        var path = await Made("untrust-git");
        var agyConfig = Path.Combine(_temp.Path, ".gemini", "antigravity-cli", "settings.json");
        var trust = new CompositeAgentTrust(new ClaudeCodeTrust(Path.Combine(_temp.Path, ".claude.json")), new AntigravityTrust(agyConfig));
        Assert.True((await trust.Trust(path, Token)).IsSuccess);

        var removed = await new GitWorktrees(trust).Remove(path, Token);

        Assert.True(removed.IsSuccess, removed.IsError ? removed.Error.Message : null);
        var agy = (JsonObject)JsonNode.Parse(await File.ReadAllTextAsync(agyConfig, Token))!;
        Assert.DoesNotContain(path.TrimEnd('/'), (agy["trustedWorkspaces"] as JsonArray ?? []).Select(static n => n?.GetValue<string>()), StringComparer.Ordinal);
    }

    [Theory]
    [InlineData("""{"path":"/a/b","branch":"x"}""", "/a/b")]
    [InlineData("""{"branch":"x"}""", null)]
    [InlineData("not json", null)]
    [InlineData("[]", null)]
    public void The_clone_path_is_read_from_cloves_json(string json, string? expected) => Assert.Equal(expected, CloveWorktrees.ClonePath(json));

    private async Task<string> Made(string name)
    {
        var path = Path.Combine(_temp.Path, "web.clove", name);
        var made = await Clove().Create(new WorktreeRequest(_repo.Path, await Head(), "b-" + name, path), Token);
        Assert.True(made.IsSuccess, made.IsError ? made.Error.Message : null);
        return path;
    }
}
