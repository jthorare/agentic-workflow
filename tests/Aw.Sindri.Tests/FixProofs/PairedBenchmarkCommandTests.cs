using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Redaction;
using Aw.Sindri.Core.CardContracts.Settings;
using Aw.Sindri.Core.FixProofs;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Infrastructure.FixProofs;
using Aw.Sindri.Infrastructure.Processes;
using Aw.Sindri.Infrastructure.Text;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Prepare;
using Aw.Sindri.Tests.Ledger;
using Aw.Sindri.Tests.Workflow.Effects;

namespace Aw.Sindri.Tests.FixProofs;

/// <summary>A benchmark on real checkouts of the base and the head.</summary>
[Lane(TestLane.Integration)]
public sealed class PairedBenchmarkCommandTests : IDisposable
{
    // prints the number in the measured tree's speed.txt, and writes down each start
#pragma warning disable MA0136 // a raw string with line ends is the readable form of this script
    private const string Bench = """
        echo "$SINDRI_PROOF_PHASE $(basename "$SINDRI_PROOF_TARGET_DIR")" >> "$LOG"
        printf 'SINDRI_PROOF_SAMPLE_JSON:{"metric":"p95","value":%s,"direction":"lowerIsBetter"}\n' "$(cat speed.txt)"

        """;
#pragma warning restore MA0136

    private readonly TempHome _home = new();
    private readonly FakeHeavySlots _slots = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private string Log => Path.Combine(_home.Path, "log");

    public void Dispose() => _home.Dispose();

    [Fact]
    public async Task Both_sides_run_in_turn_and_the_pull_requests_own_copy_of_the_benchmark_never_does()
    {
        using var repo = await TempGitRepo.Create();
        var start = await Commit(repo, ("bench.sh", Bench), ("speed.txt", "100"));
        var head = await Commit(repo, ("bench.sh", "echo cheated >> \"$LOG\"\n"), ("speed.txt", "50"));

        var ran = (await Run(repo.Path, start, head)).Value;

        Assert.Equal([100.0, 100, 100], ran.Benchmark!.Base.Select(static r => r[0].Value));
        Assert.Equal([50.0, 50, 50], ran.Benchmark.Head.Select(static r => r[0].Value));
        Assert.True(ran.RunnerChanged);
        Assert.Equal(
            ["setup base", "setup head", "warmup base", "warmup head", "measure base", "measure head", "measure head", "measure base", "measure base", "measure head"],
            await File.ReadAllLinesAsync(Log, Token), StringComparer.Ordinal);
        Assert.Equal(["sindri proof benchmark setup", "sindri proof benchmark"], _slots.Holders);
        Assert.Equal(0, _slots.Held);
    }

    [Fact]
    public async Task A_card_that_needs_no_better_value_runs_once_on_the_head_and_keeps_nobody_waiting()
    {
        using var repo = await TempGitRepo.Create();
        var start = await Commit(repo, ("bench.sh", "echo start\n"));
        var head = await Commit(repo, ("bench.sh", "echo ran on the head\n"));

        var ran = (await Run(repo.Path, start, head, ProofPolicyMode.InvariantOnly)).Value;

        Assert.Equal(("ran on the head\n", null), (ran.Stdout, ran.Benchmark));
        Assert.Empty(_slots.Holders);
    }

    [Fact]
    public async Task A_busy_computer_a_base_that_fails_and_a_benchmark_the_base_lacks_are_nobodys_fault()
    {
        using var repo = await TempGitRepo.Create();
        var start = await Commit(repo, ("bench.sh", Bench), ("speed.txt", "100"), ("red.sh", "[ \"$SINDRI_PROOF_TARGET_DIR\" = \"$SINDRI_PROOF_HEAD_DIR\" ] || exit 2\n"));
        var head = await Commit(repo, ("new.sh", Bench), ("speed.txt", "50"));

        Assert.Equal("SND-PROOF-011", (await Run(repo.Path, start, head, script: "new.sh")).Error.Code);
        Assert.Equal("SND-PROOF-011", (await Run(repo.Path, start, head, script: "red.sh")).Error.Code);
        _slots.Busy = true;
        Assert.Equal("SND-PROOF-011", (await Run(repo.Path, start, head)).Error.Code);
    }

    [Fact]
    public async Task A_head_that_fails_says_how_it_ended()
    {
        using var repo = await TempGitRepo.Create();
        var start = await Commit(repo, ("bench.sh", "[ \"$SINDRI_PROOF_TARGET_DIR\" = \"$SINDRI_PROOF_BASE_DIR\" ] || exit 2\n"));
        var head = await Commit(repo, ("speed.txt", "50"));

        Assert.Equal(2, (await Run(repo.Path, start, head)).Value.ExitCode);
    }

    private static async Task<string> Commit(TempGitRepo repo, params (string Name, string Text)[] files)
    {
        foreach (var (name, text) in files)
        {
            await File.WriteAllTextAsync(Path.Combine(repo.Path, name), text, Token);
        }

        _ = await repo.Git("add", ".");
        await TempGitRepo.GitAs(repo.Path, "commit", "-qm", "step");
        return (await repo.Git("rev-parse", "HEAD")).Trim();
    }

    private ValueTask<Result<ProofCommandRun>> Run(string repo, string start, string head, ProofPolicyMode policy = ProofPolicyMode.MetricDelta, string script = "bench.sh")
    {
        var process = new ProofProcess(new ProcessToolRunner(), new RedactingScrubber(Redactor.Default), () => new Dictionary<string, string>(StringComparer.Ordinal));
        var commands = new CheckoutProofCommands(
            process, new PairedBenchmarkCommand(process, _slots, TimeProvider.System), new FileProofBaselines(new FakeSindriHome(_home.Path)));
        var config = new ProofRunnerConfig(["env", "LOG=" + Log, "sh", script], ProofRunnerMode.PairedBenchmark, TimeoutSeconds: 30) { Benchmark = new ProofBenchmarkConfig(Samples: 3) };
        return commands.Run(new ProofCommandAsk(repo, 1, head, BoardCardId.From("crd-a"), "run-1", config) { Policy = policy, BaseBranch = "main", BaseSha = start }, Token);
    }
}
