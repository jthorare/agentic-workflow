using Aw.Meta.Core;
using Aw.Meta.Core.Commands;
using Aw.Meta.Features.Health;
using Aw.Meta.Testing;

namespace Aw.Meta.Tests.Commands;

/// <summary>
/// #5320: a parsed git or gh answer is kept up to a fixed cap, and one that reaches the cap is refused. The runner keeps the last
/// characters and does not say that it dropped the start, so each cut answer here still parses: only the refusal stops it.
/// </summary>
public sealed class WholeOutputTests
{
    private const string OnePull = """[{"number":5,"state":"MERGED","headRefOid":"h"}]""";

    private readonly MetaWorld _world = new();

    // What the real runner gives back for a command that printed this: the last TailCharacters characters of each stream.
    private static CommandResult Printed(CommandRequest request, string stdout, string stderr = "", int exitCode = 0, bool timedOut = false) =>
        new(exitCode, Tail(stdout, request.TailCharacters), Tail(stderr, request.TailCharacters), timedOut);

    private static string Tail(string text, int characters) => text.Length > characters ? text[^characters..] : text;

    private Task<string?> HealthWarning(string metaBuildPaths)
    {
        _ = _world.Runner
            .When("rev-parse --verify -q origin/main^{commit}", "m41n\n")
            .When("show origin/main:scripts/meta-build-paths.txt", request => Printed(request, metaBuildPaths))
            .When("diff --quiet", exitCode: 0);
        var build = new InMemoryBuildInfo { Stamp = new("meta1", "2026-11-28T10:00:00Z", "Linux", "linux-x64") };
        var check = new BinaryStaleCheck(_world.Runner, new InMemoryInstalledBinaries(), build, _world.Values, _world.Paths with { Toolkit = "/kit" });
        return check.Warning(CancellationToken.None).AsTask();
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_gh_answer_over_the_cap_is_refused_even_when_the_part_that_is_left_parses()
    {
        _ = _world.Runner.When("gh pr list", request => Printed(request, "lost" + new string(' ', WholeOutput.CharacterCap) + OnePull));

        var list = await _world.Repo.List("/work");

        Assert.True(list.IsError);
        Assert.Equal(MetaErrors.CommandFailed.Code, list.Error.Code);
        Assert.Contains("gh pr list: output over the cap of 16777216 characters", list.Error.Message, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_gh_answer_one_character_under_the_cap_is_read_whole()
    {
        var stdout = OnePull + new string(' ', WholeOutput.CharacterCap - OnePull.Length - 1);
        _ = _world.Runner.When("gh pr list", request => Printed(request, stdout));

        var list = await _world.Repo.List("/work");

        Assert.True(list.IsSuccess, list.IsError ? list.Error.Message : string.Empty);
        Assert.Equal(5, Assert.Single(list.Value).Number);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Required_checks_with_stderr_over_the_cap_are_refused()
    {
        var stderr = new string('x', WholeOutput.CharacterCap) + "no required checks reported";
        _ = _world.Runner.When("gh pr checks", request => Printed(request, string.Empty, stderr, exitCode: 1));

        var checks = await _world.Repo.RequiredChecks("/work", 190);

        Assert.True(checks.IsError);
        Assert.Contains("output over the cap", checks.Error.Message, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_call_that_timed_out_with_output_over_the_cap_still_stops_a_failing_fast_copy()
    {
        _ = _world.Runner.When("gh pr list", request => Printed(request, new string('x', WholeOutput.CharacterCap), exitCode: -1, timedOut: true));
        var repo = _world.Repo.FailingFast();

        var first = await repo.List("/work");
        var second = await repo.List("/work");

        Assert.Contains("output over the cap", first.Error.Message, StringComparison.Ordinal);
        Assert.Contains("skipped after a network failure", second.Error.Message, StringComparison.Ordinal);
        _ = Assert.Single(_world.Runner.Requests);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Health_reads_a_meta_build_paths_over_64_KB_whole()
    {
        var comment = "# " + new string('x', CommandRequest.DefaultTailCharacters) + "\n";

        var line = await HealthWarning("global.json\n" + comment + "src/Meta\n");

        Assert.Null(line);
        Assert.Contains("git -C /kit diff --quiet meta1...m41n -- global.json src/Meta", _world.Runner.Lines, StringComparer.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Health_calls_aw_meta_unknown_when_meta_build_paths_is_over_the_cap()
    {
        var line = await HealthWarning("global.json\n" + new string('\n', WholeOutput.CharacterCap) + "src/Meta\n");

        Assert.NotNull(line);
        Assert.Contains("unknown: aw-meta (origin/main has no readable scripts/meta-build-paths.txt)", line, StringComparison.Ordinal);
        Assert.DoesNotContain(_world.Runner.Lines, static l => l.Contains("diff --quiet", StringComparison.Ordinal));
    }
}
