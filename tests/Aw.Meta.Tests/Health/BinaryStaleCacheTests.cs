using Aw.Meta.Core;
using Aw.Meta.Core.Commands;
using Aw.Meta.Features.Health;
using Aw.Meta.Testing;

namespace Aw.Meta.Tests.Health;

// Issue #4578: the binary drift check keeps one verdict row per binary (health.binary-drift.<name> = <fingerprint>=<verdict>), never one
// row per fingerprint, and stops calling git for the rest of a health run once one git call times out.
public sealed class BinaryStaleCacheTests
{
    private const string KeyPrefix = "health.binary-drift.";

    private const string TimedOutDetail = "git timed out, so it wasn't compared";

    private readonly MetaWorld _world = new();

    private readonly InMemoryInstalledBinaries _binaries = new();

    private readonly InMemoryBuildInfo _build = new() { Stamp = new("meta1", "2026-11-28T10:00:00Z", "Linux", "linux-x64") };

    private MetaPaths Paths => _world.Paths with { Toolkit = "/kit" };

    private static CommandResult TimedOut(CommandRequest request) => new(-1, string.Empty, string.Empty, TimedOut: true);

    private Task<string?> Warning(InMemoryCommandRunner? runner = null, InMemoryInstalledBinaries? binaries = null) =>
        new BinaryStaleCheck(runner ?? _world.Runner, binaries ?? _binaries, _build, _world.Values, Paths).Warning(CancellationToken.None).AsTask();

    // origin/main at <paramref name="main"/>, with aw-meta's inputs (src/Meta) unchanged since meta1.
    private static InMemoryCommandRunner OriginMain(InMemoryCommandRunner runner, string main)
    {
        _ = runner.When("rev-parse --verify -q origin/main^{commit}", stdout: main + "\n");
        _ = runner.When("show origin/main:scripts/meta-build-paths.txt", stdout: "src/Meta\n");
        return runner.When($"diff --quiet meta1...{main} -- src/Meta", exitCode: 0);
    }

    private static int Diffs(InMemoryCommandRunner runner, string revision) =>
        runner.Lines.Count(l => l.Contains($"diff --quiet {revision}...", StringComparison.Ordinal));

    private int Git(string verb) => _world.Runner.Lines.Count(l => l.Contains(verb, StringComparison.Ordinal));

    [Fact, Trait("Lane", "unit")]
    public async Task A_git_timeout_makes_the_binaries_after_it_unknown_without_more_git_calls()
    {
        _ = OriginMain(_world.Runner, "m41n");
        _ = _binaries.With("judge", "bbb", "src/Judge").With("sindri", "aaa", "src/Sindri");
        _ = _world.Runner.When("diff --quiet bbb...m41n", TimedOut);
        _ = _world.Runner.When("diff --quiet aaa...m41n", exitCode: 1);

        var line = await Warning();

        Assert.NotNull(line);
        Assert.Contains($"judge ({TimedOutDetail})", line, StringComparison.Ordinal);
        Assert.Contains($"sindri ({TimedOutDetail})", line, StringComparison.Ordinal);
        Assert.DoesNotContain("stale", line, StringComparison.Ordinal);
        Assert.Equal(0, Diffs(_world.Runner, "aaa"));
        Assert.Contains("Fix: aw-meta health again", line, StringComparison.Ordinal);
        Assert.DoesNotContain("install-cs.sh", line, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_timeout_resolving_origin_main_makes_every_binary_unknown_with_no_more_git()
    {
        _ = _world.Runner.When("rev-parse --verify -q origin/main^{commit}", TimedOut);
        _ = _binaries.With("judge", "bbb", "src/Judge");

        var line = await Warning();

        Assert.NotNull(line);
        Assert.Contains($"aw-meta ({TimedOutDetail})", line, StringComparison.Ordinal);
        Assert.Contains($"judge ({TimedOutDetail})", line, StringComparison.Ordinal);
        Assert.DoesNotContain("has no origin/main", line, StringComparison.Ordinal);
        _ = Assert.Single(_world.Runner.Lines);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_timeout_reading_meta_build_paths_stops_git_for_the_run()
    {
        _ = _world.Runner.When("rev-parse --verify -q origin/main^{commit}", stdout: "m41n\n");
        _ = _world.Runner.When("show origin/main:scripts/meta-build-paths.txt", TimedOut);
        _ = _binaries.With("judge", "bbb", "src/Judge");

        var line = await Warning();

        Assert.NotNull(line);
        Assert.Contains($"aw-meta ({TimedOutDetail})", line, StringComparison.Ordinal);
        Assert.Contains($"judge ({TimedOutDetail})", line, StringComparison.Ordinal);
        Assert.Equal(0, Git("diff"));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_runner_error_on_meta_build_paths_names_that_file()
    {
        // No rule for `git show`: the fake answers it with an error result, as a git that can't start does.
        _ = _world.Runner.When("rev-parse --verify -q origin/main^{commit}", stdout: "m41n\n");
        _ = _world.Runner.When("diff --quiet bbb...m41n -- src/Judge", exitCode: 0);
        _ = _binaries.With("judge", "bbb", "src/Judge");

        var line = await Warning();

        Assert.NotNull(line);
        Assert.Contains("unknown: aw-meta (origin/main has no readable scripts/meta-build-paths.txt)", line, StringComparison.Ordinal);
        Assert.DoesNotContain("judge", line, StringComparison.Ordinal);
        Assert.Equal(1, Diffs(_world.Runner, "bbb"));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_cached_current_verdict_is_reused_with_no_git_diff()
    {
        _ = OriginMain(_world.Runner, "m41n");
        _ = _binaries.With("judge", "bbb", "src/Judge");
        _ = _world.Runner.When("diff --quiet bbb...m41n -- src/Judge", exitCode: 0);

        Assert.Null(await Warning());
        Assert.Null(await Warning());

        Assert.Equal(1, Diffs(_world.Runner, "bbb"));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task An_unknown_verdict_is_not_cached()
    {
        _ = OriginMain(_world.Runner, "m41n");
        _ = _binaries.With("judge", "bbb", "src/Judge");
        _ = _world.Runner.When("diff --quiet bbb...m41n -- src/Judge", exitCode: 128);

        _ = await Warning();
        var second = await Warning();

        Assert.NotNull(second);
        Assert.Contains("unknown: judge (git can't compare bbb with origin/main)", second, StringComparison.Ordinal);
        Assert.Equal(2, Diffs(_world.Runner, "bbb"));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_changed_pathspec_list_misses_the_cache()
    {
        _ = OriginMain(_world.Runner, "m41n");
        _ = _binaries.With("judge", "bbb", "src/Judge");
        _ = _world.Runner.When("diff --quiet bbb...m41n -- src/Judge src/Aw.Kernel", exitCode: 1);
        _ = _world.Runner.When("diff --quiet bbb...m41n -- src/Judge", exitCode: 0);
        Assert.Null(await Warning());

        var line = await Warning(binaries: new InMemoryInstalledBinaries().With("judge", "bbb", "src/Judge", "src/Aw.Kernel"));

        Assert.NotNull(line);
        Assert.Contains("stale: judge (built at bbb)", line, StringComparison.Ordinal);
        Assert.Contains("git -C /kit diff --quiet bbb...m41n -- src/Judge src/Aw.Kernel", _world.Runner.Lines, StringComparer.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task The_cache_holds_one_row_per_binary_after_origin_main_moves_twice()
    {
        _ = _binaries.With("sindri", "aaa", "src/Sindri");
        foreach (var (main, diff) in new[] { ("m1", 0), ("m2", 0), ("m3", 1) })
        {
            var runner = OriginMain(new InMemoryCommandRunner(), main).When($"diff --quiet aaa...{main} -- src/Sindri", exitCode: diff);
            _ = await Warning(runner);
        }

        Assert.Equal([KeyPrefix + "aw-meta", KeyPrefix + "sindri"], _world.Values.Keys.Where(static k => k.StartsWith(KeyPrefix, StringComparison.Ordinal)), StringComparer.Ordinal);
        var kept = await _world.Values.Get(KeyPrefix + "sindri", CancellationToken.None);
        Assert.EndsWith("=Stale", kept.Value, StringComparison.Ordinal);
    }
}
