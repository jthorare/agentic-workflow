using Aw.Meta.Core;
using Aw.Meta.Core.Commands;
using Aw.Meta.Features.Health;
using Aw.Meta.Testing;
using Aw.Meta.Tests.Reserve;

namespace Aw.Meta.Tests.Health;

// Issue #4249: aw-meta health names an installed binary whose inputs changed on origin/main since it was built, so a box stops running
// a binary from before a fix without anyone noticing (meta's own aw-meta lacked #4554's fix and nothing said so).
public sealed class BinaryStaleHealthTests
{
    private const string Main = "m41n";

    private readonly MetaWorld _world = new();

    private readonly InMemoryInstalledBinaries _binaries = new();

    private readonly InMemoryBuildInfo _build = new() { Stamp = new("meta1", "2026-11-28T10:00:00Z", "Linux", "linux-x64") };

    private MetaPaths Paths => _world.Paths with { Toolkit = "/kit" };

    private BinaryStaleCheck Check => new(_world.Runner, _binaries, _build, _world.Values, Paths);

    private Task<string?> Warning() => Check.Warning(CancellationToken.None).AsTask();

    // origin/main resolves, and aw-meta's own inputs (origin/main's scripts/meta-build-paths.txt) are unchanged since its commit.
    private void OriginMain(string main = Main, int metaDiff = 0)
    {
        _ = _world.Runner.When("rev-parse --verify -q origin/main^{commit}", stdout: main + "\n");
        _ = _world.Runner.When("show origin/main:scripts/meta-build-paths.txt", stdout: "# The files aw-meta is built from\nglobal.json\n\nsrc/Meta\n");
        _ = _world.Runner.When($"diff --quiet meta1...{main} -- global.json src/Meta", exitCode: metaDiff);
    }

    private void Diff(string revision, string paths, int exitCode, string main = Main) =>
        _world.Runner.When($"diff --quiet {revision}...{main} -- {paths}", exitCode: exitCode);

    private int Diffs(string revision) => _world.Runner.Lines.Count(l => l.Contains($"diff --quiet {revision}...", StringComparison.Ordinal));

    [Fact, Trait("Lane", "unit")]
    public async Task A_binary_whose_inputs_changed_on_origin_main_is_named_with_the_install_fix()
    {
        OriginMain();
        _ = _binaries.With("sindri", "aaa", "src/Sindri", "src/Aw.Kernel").With("judge", "bbb", "src/Judge");
        Diff("aaa", "src/Sindri src/Aw.Kernel", exitCode: 1);
        Diff("bbb", "src/Judge", exitCode: 0);

        var line = await Warning();

        Assert.NotNull(line);
        Assert.DoesNotContain("\n", line, StringComparison.Ordinal);
        Assert.Contains("stale: sindri (built at aaa)", line, StringComparison.Ordinal);
        Assert.DoesNotContain("judge", line, StringComparison.Ordinal);
        Assert.DoesNotContain("aw-meta", line, StringComparison.Ordinal);
        Assert.Contains("Fix: scripts/install-cs.sh", line, StringComparison.Ordinal);
        Assert.Contains("git -C /kit diff --quiet aaa...m41n -- src/Sindri src/Aw.Kernel", _world.Runner.Lines, StringComparer.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Every_binary_current_gives_no_line()
    {
        OriginMain();
        _ = _binaries.With("judge", "bbb", "src/Judge");
        Diff("bbb", "src/Judge", exitCode: 0);

        Assert.Null(await Warning());
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_stale_aw_meta_names_install_meta_as_its_fix()
    {
        OriginMain(metaDiff: 1);

        var line = await Warning();

        Assert.NotNull(line);
        Assert.Contains("stale: aw-meta (built at meta1)", line, StringComparison.Ordinal);
        Assert.Contains("scripts/install-meta.sh", line, StringComparison.Ordinal);
        Assert.DoesNotContain("install-cs.sh", line, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_binary_with_no_recorded_paths_is_unknown_never_current()
    {
        OriginMain();
        _ = _binaries.With("judge", "bbb", paths: null);

        var line = await Warning();

        Assert.NotNull(line);
        Assert.Contains("unknown: judge (no input paths recorded: installed before #4249)", line, StringComparison.Ordinal);
        Assert.Contains("Fix: scripts/install-cs.sh", line, StringComparison.Ordinal);
        Assert.Equal(0, Diffs("bbb"));
    }

    // A timeout on this call is BinaryStaleCacheTests' case: it stops git for the run instead.
    [Fact, Trait("Lane", "unit")]
    public async Task An_unreadable_meta_build_paths_names_that_file_not_an_old_install()
    {
        _ = _world.Runner.When("rev-parse --verify -q origin/main^{commit}", stdout: Main + "\n");
        _ = _world.Runner.When("show origin/main:scripts/meta-build-paths.txt", _ => new CommandResult(128, string.Empty, "fatal: path not in origin/main", TimedOut: false));
        _ = _binaries.With("judge", "bbb", paths: null);

        var line = await Warning();

        Assert.NotNull(line);
        Assert.Contains("aw-meta (origin/main has no readable scripts/meta-build-paths.txt)", line, StringComparison.Ordinal);
        Assert.Contains("judge (no input paths recorded: installed before #4249)", line, StringComparison.Ordinal);
        Assert.Contains("Fix: git -C /kit fetch origin, then scripts/install-cs.sh, then scripts/install-meta.sh", line, StringComparison.Ordinal);
        Assert.Equal(0, Diffs("meta1"));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_meta_build_paths_with_no_pathspec_is_unknown()
    {
        _ = _world.Runner.When("rev-parse --verify -q origin/main^{commit}", stdout: Main + "\n");
        _ = _world.Runner.When("show origin/main:scripts/meta-build-paths.txt", stdout: "# nothing yet\n\n");

        var line = await Warning();

        Assert.NotNull(line);
        Assert.Contains("unknown: aw-meta (origin/main's scripts/meta-build-paths.txt lists no input paths)", line, StringComparison.Ordinal);
        Assert.Equal(0, Diffs("meta1"));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_build_from_uncommitted_changes_is_unknown()
    {
        OriginMain();
        _ = _binaries.With("judge", "bbb-dirty", "src/Judge");

        var line = await Warning();

        Assert.NotNull(line);
        Assert.Contains("unknown: judge (built from uncommitted changes at bbb)", line, StringComparison.Ordinal);
        Assert.Equal(0, Diffs("bbb"));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task An_unstamped_aw_meta_is_unknown()
    {
        OriginMain();
        _build.Stamp = _build.Stamp with { Commit = "unknown" };

        var line = await Warning();

        Assert.NotNull(line);
        Assert.Contains("unknown: aw-meta (not stamped with a commit)", line, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_reused_binary_with_no_revision_is_unknown_never_silent()
    {
        OriginMain();
        _ = _binaries.With("judge", "", "src/Judge");

        var line = await Warning();

        Assert.NotNull(line);
        Assert.Contains("unknown: judge (not stamped with a commit)", line, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_revision_git_cannot_find_is_unknown_with_the_fetch_fix()
    {
        OriginMain();
        _ = _binaries.With("judge", "bbb", "src/Judge");
        Diff("bbb", "src/Judge", exitCode: 128);

        var line = await Warning();

        Assert.NotNull(line);
        Assert.Contains("unknown: judge (git can't compare bbb with origin/main)", line, StringComparison.Ordinal);
        Assert.Contains("git -C /kit fetch origin", line, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task No_origin_main_makes_every_binary_unknown_in_one_line()
    {
        _ = _world.Runner.When("rev-parse", exitCode: 128);
        _ = _binaries.With("judge", "bbb", "src/Judge").With("sindri", "aaa", "src/Sindri");

        var line = await Warning();

        Assert.NotNull(line);
        Assert.Contains("unknown: aw-meta, judge, sindri (the toolkit checkout /kit has no origin/main)", line, StringComparison.Ordinal);
        Assert.Contains("git -C /kit fetch origin", line, StringComparison.Ordinal);
        Assert.DoesNotContain(_world.Runner.Lines, l => l.Contains("diff", StringComparison.Ordinal));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_mixed_install_names_the_stale_and_the_unknown_but_not_the_current()
    {
        OriginMain();
        _ = _binaries.With("judge", "bbb", "src/Judge").With("sindri", "aaa", "src/Sindri").With("ui-evidence", "ccc", paths: null);
        Diff("bbb", "src/Judge", exitCode: 0);
        Diff("aaa", "src/Sindri", exitCode: 1);

        var line = await Warning();

        Assert.NotNull(line);
        Assert.DoesNotContain("\n", line, StringComparison.Ordinal);
        Assert.Contains("stale: sindri (built at aaa)", line, StringComparison.Ordinal);
        Assert.Contains("unknown: ui-evidence", line, StringComparison.Ordinal);
        Assert.DoesNotContain("judge", line, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_second_health_run_on_the_same_origin_main_reuses_the_verdict_without_git_diff()
    {
        OriginMain();
        _ = _binaries.With("sindri", "aaa", "src/Sindri");
        Diff("aaa", "src/Sindri", exitCode: 1);

        var first = await Warning();
        var second = await Warning();

        Assert.Equal(first, second);
        Assert.Equal(1, Diffs("aaa"));
        Assert.Equal(1, Diffs("meta1"));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_moved_origin_main_compares_again()
    {
        OriginMain();
        _ = _binaries.With("sindri", "aaa", "src/Sindri");
        Diff("aaa", "src/Sindri", exitCode: 0);
        Assert.Null(await Warning());

        var moved = new MetaWorld();
        _ = moved.Runner.When("rev-parse --verify -q origin/main^{commit}", stdout: "n3w\n");
        _ = moved.Runner.When("show origin/main:scripts/meta-build-paths.txt", stdout: "src/Meta\n");
        _ = moved.Runner.When("diff --quiet meta1...n3w -- src/Meta", exitCode: 0);
        _ = moved.Runner.When("diff --quiet aaa...n3w -- src/Sindri", exitCode: 1);
        var line = await new BinaryStaleCheck(moved.Runner, _binaries, _build, _world.Values, Paths).Warning(CancellationToken.None);

        Assert.NotNull(line);
        Assert.Contains("stale: sindri", line, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task An_unreadable_build_record_is_unknown()
    {
        OriginMain();
        _binaries.Unreadable = true;

        var line = await Warning();

        Assert.NotNull(line);
        Assert.Contains("unknown: the installed build's record can't be read", line, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task One_unreadable_build_record_is_unknown_and_the_others_are_still_judged()
    {
        OriginMain();
        _ = _binaries.WithUnreadable("judge").With("sindri", "aaa", "src/Sindri");
        Diff("aaa", "src/Sindri", exitCode: 1);

        var line = await Warning();

        Assert.NotNull(line);
        Assert.Contains("stale: sindri (built at aaa)", line, StringComparison.Ordinal);
        Assert.Contains("unknown: judge (its build record can't be read)", line, StringComparison.Ordinal);
        Assert.DoesNotContain("the installed build's record can't be read", line, StringComparison.Ordinal);
        Assert.Contains("Fix: scripts/install-cs.sh", line, StringComparison.Ordinal);
        Assert.DoesNotContain(_world.Runner.Lines, l => l.Contains("diff --quiet ...", StringComparison.Ordinal));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Without_a_checkout_every_binary_is_unknown_and_nothing_is_compared()
    {
        _ = _binaries.With("judge", "bbb", "src/Judge");
        var check = new BinaryStaleCheck(_world.Runner, _binaries, _build, _world.Values, Paths with { Toolkit = null });

        var line = await check.Warning(CancellationToken.None);

        Assert.Equal("unknown: every installed binary (no toolkit checkout to compare with). Fix: set AW_TOOLKIT or link ~/.agentic-workflow/toolkit", line);
        Assert.Empty(_world.Runner.Lines);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Health_carries_the_line_without_raising_attention()
    {
        OriginMain(metaDiff: 1);
        var service = new HealthService(
            new HostProbe(_world.Processes, _world.Resources, new OomPolicyCheck(_world.Runner, _world.Paths), new ScriptStaleCheck(_world.Runner, Paths), Check),
            new LaneCheck(_world.Config, new Core.Coordination.MissingLanes(_world.Sessions, _world.Messages, _world.Lanes), _world.LaneHealth, _world.Context),
            new OrphanKiller(_world.Processes, _world.Log, _world.Clock),
            _world.Values,
            _world.Config,
            Worlds.Advisor(_world),
            _world.Clock);

        var result = await service.Handle(new HealthRequest(KillOrphans: false), CancellationToken.None);

        Assert.True(result.IsSuccess, result.IsError ? result.Error.Message : string.Empty);
        Assert.Contains("stale: aw-meta", result.Value.StaleBinaries, StringComparison.Ordinal);
        Assert.False(result.Value.Attention);
    }
}
