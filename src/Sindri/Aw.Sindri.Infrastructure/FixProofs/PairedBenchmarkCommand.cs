using System.Globalization;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.CardContracts.Settings;
using Aw.Sindri.Core.FixProofs;
using Aw.Sindri.Core.Locks;
using Aw.Sindri.Infrastructure.Processes;

namespace Aw.Sindri.Infrastructure.FixProofs;

/// <summary>
/// Measures the commit that a pull request started from and its head in turn, with no other heavy job beside it. The benchmark's own file always comes from the base, so a pull request
/// can't change how it is measured.
/// </summary>
/// <param name="process">Starts the command.</param>
/// <param name="slots">Keeps other heavy jobs away.</param>
/// <param name="clock">The time.</param>
internal sealed class PairedBenchmarkCommand(ProofProcess process, IHeavySlots slots, TimeProvider clock)
{
    private const string Holder = "sindri proof benchmark";

    /// <summary>Measures both sides.</summary>
    /// <param name="ask">The run.</param>
    /// <param name="folder">Its folders; the head is checked out already.</param>
    /// <param name="cancellationToken">Stops it.</param>
    /// <returns>The samples, the first run that failed, or why nothing was measured.</returns>
    internal async ValueTask<Result<ProofCommandRun>> Run(ProofCommandAsk ask, ProofRunFolder folder, CancellationToken cancellationToken)
    {
        var from = await ProofCheckouts.MergeBase(ask, cancellationToken).ConfigureAwait(false);
        if (from.IsError)
        {
            return from.Error;
        }

        if (await ProofCheckouts.Place(ask.RepoPath, from.Value, folder.Base, cancellationToken).ConfigureAwait(false) is { } failed)
        {
            return failed;
        }

        var (command, files) = FromBase(ask.Config.Command, folder);
        if (command is null)
        {
            return SindriErrors.ProofToolError.With(
                "The benchmark's own file is not on the base branch yet, so the pull request would bring its own measure "
                    + "(fix: merge the benchmark first, or set the card to invariant-only)");
        }

        var changed = await ProofCheckouts.Changes(ask, from.Value, files, cancellationToken).ConfigureAwait(false);
        var bench = new Bench(ask, folder, command, ask.Config.Benchmark ?? new ProofBenchmarkConfig());
        var ready = await Prepare(bench, cancellationToken).ConfigureAwait(false);
        var measured = ready.IsError || ready.Value is not null ? ready : await Measure(bench, cancellationToken).ConfigureAwait(false);
        return measured.IsError ? measured.Error
            : measured.Value is { } early ? early with { RunnerChanged = changed }
            : new ProofCommandRun(0, string.Empty, string.Empty, Pack: null, new Dictionary<ProofSide, ReadOnlyMemory<byte>>())
            {
                Benchmark = new PairedBenchmarkRun(bench.Base, bench.Head),
                RunnerChanged = changed,
            };
    }

    // builds both sides beside other jobs, so that the measured part keeps them waiting as short as it can
    private async ValueTask<Result<ProofCommandRun?>> Prepare(Bench bench, CancellationToken cancellationToken)
    {
        if (bench.Config.WarmupRuns == 0)
        {
            return (ProofCommandRun?)null;
        }

        var taken = await slots.Take(
            Holder + " setup", TimeSpan.FromSeconds(bench.Config.HeavySlotWaitSeconds), waiting: null, cancellationToken).ConfigureAwait(false);
        if (taken.IsError || taken.Value.Lease is not { } slot)
        {
            return taken.IsError ? taken.Error : SindriErrors.ProofToolError.With($"No heavy slot came free to build the benchmark ({taken.Value.Busy})");
        }

        await using (slot.ConfigureAwait(false))
        {
            return await Pair(bench, "setup", sample: 0, until: null, cancellationToken).ConfigureAwait(false);
        }
    }

    private async ValueTask<Result<ProofCommandRun?>> Measure(Bench bench, CancellationToken cancellationToken)
    {
        var taken = await slots.TakeExclusive(Holder, TimeSpan.FromSeconds(bench.Config.HeavySlotWaitSeconds), waiting: null,
            cancellationToken).ConfigureAwait(false);
        if (taken.IsError || taken.Value.Lease is not { } barrier)
        {
            return taken.IsError ? taken.Error : SindriErrors.ProofToolError.With($"The computer stayed busy, so nothing was measured ({taken.Value.Busy})");
        }

        await using (barrier.ConfigureAwait(false))
        {
            var until = clock.GetUtcNow() + TimeSpan.FromSeconds(bench.Config.ExclusiveHoldSeconds);
            for (var i = 1; i <= bench.Config.WarmupRuns + bench.Config.Samples; i++)
            {
                var sample = i - bench.Config.WarmupRuns;
                var ended = await Pair(bench, sample > 0 ? "measure" : "warmup", Math.Max(sample, 0), until, cancellationToken).ConfigureAwait(false);
                if (ended.IsError || ended.Value is not null)
                {
                    return ended;
                }
            }

            return (ProofCommandRun?)null;
        }
    }

    // one run of each side; the side that goes first changes every time, so a computer that gets slower hurts both
    private async ValueTask<Result<ProofCommandRun?>> Pair(Bench bench, string phase, int sample, DateTimeOffset? until, CancellationToken cancellationToken)
    {
        var headFirst = sample % 2 == 0 && sample > 0;
        foreach (var head in (bool[])[headFirst, !headFirst])
        {
            var ended = await One(bench, head, (phase, sample), until, cancellationToken).ConfigureAwait(false);
            if (ended.IsError || ended.Value is not null)
            {
                return ended;
            }
        }

        return (ProofCommandRun?)null;
    }

    private async ValueTask<Result<ProofCommandRun?>> One(Bench bench, bool head, (string Phase, int Sample) step, DateTimeOffset? until,
        CancellationToken cancellationToken)
    {
        var limit = TimeSpan.FromSeconds(bench.Ask.Config.TimeoutSeconds);
        if (until is { } end && end - clock.GetUtcNow() < limit)
        {
            limit = end - clock.GetUtcNow();
        }

        if (limit <= TimeSpan.Zero)
        {
            return SindriErrors.ProofToolError.With(string.Create(
                CultureInfo.InvariantCulture,
                $"The benchmark kept other jobs waiting for its full {bench.Config.ExclusiveHoldSeconds} s (fix: fewer samples, or a shorter run)"));
        }

        var ran = await process.Run(bench.Ask, bench.Start(head, step), limit, cancellationToken).ConfigureAwait(false);
        if (ran.IsError)
        {
            return ran.Error;
        }

        if (ran.Value.ExitCode != 0)
        {
            return Failed(ran.Value, head, step.Phase);
        }

        if (step.Phase != "measure")
        {
            return (ProofCommandRun?)null;
        }

        var samples = BenchmarkSampleLines.Read(ran.Value.Output);
        if (samples.IsError)
        {
            return samples.Error;
        }

        (head ? bench.Head : bench.Base).Add(samples.Value);
        return (ProofCommandRun?)null;
    }

    // why: a base that fails is never the change's fault
    private Result<ProofCommandRun?> Failed(ToolRun run, bool head, string phase)
    {
        var (output, complaint) = process.Said(run);
        return head
            ? new ProofCommandRun(run.ExitCode, output, complaint, Pack: null, new Dictionary<ProofSide, ReadOnlyMemory<byte>>())
            : SindriErrors.ProofToolError.With(string.Create(CultureInfo.InvariantCulture,
                $"The {phase} run on the base ended with {run.ExitCode}, so there is nothing to compare with: {complaint}"));
    }

    // the command with every file of the repository in it taken from the base, and those files
    private static (IReadOnlyList<string>? Command, IReadOnlyList<string> Files) FromBase(IReadOnlyList<string> named, ProofRunFolder folder)
    {
        List<string> command = [];
        List<string> files = [];
        foreach (var (at, word) in named.Index())
        {
            // a first word without a '/' is a program of the computer, as 'node'
            var program = at == 0 && !word.Contains('/', StringComparison.Ordinal);
            var inBase = program ? null : ProofStart.InTree(folder.Base, word);
            if (inBase is null && !program && OnlyInHead(at, word, folder))
            {
                return (null, []);
            }

            command.Add(inBase ?? word);
            if (inBase is not null)
            {
                files.Add(ProofStart.Relative(word));
            }
        }

        return (command, files);
    }

    // why a program counts without a look at the head: a command in the repository that the base does not have can't run there
    private static bool OnlyInHead(int at, string word, ProofRunFolder folder) =>
        !Path.IsPathRooted(word) && (at == 0 || ProofStart.InTree(folder.Head, word) is not null);

    private sealed record Bench(ProofCommandAsk Ask, ProofRunFolder Folder, IReadOnlyList<string> Command, ProofBenchmarkConfig Config)
    {
        internal List<IReadOnlyList<ProofBenchmarkSample>> Base { get; } = [];

        internal List<IReadOnlyList<ProofBenchmarkSample>> Head { get; } = [];

        internal ProofStart Start(bool head, (string Phase, int Sample) step)
        {
            var tree = head ? Folder.Head : Folder.Base;
            return new ProofStart(Command[0], [.. Command.Skip(1)], tree, new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["SINDRI_PROOF_DIR"] = Folder.Written,
                ["SINDRI_PROOF_PHASE"] = step.Phase,
                ["SINDRI_PROOF_SAMPLE"] = step.Sample.ToString(CultureInfo.InvariantCulture),
                ["SINDRI_PROOF_TARGET_DIR"] = tree,
                ["SINDRI_PROOF_BASE_DIR"] = Folder.Base,
                ["SINDRI_PROOF_HEAD_DIR"] = Folder.Head,
                // why: a 'heavy' inside the command would wait for the very barrier that its parent holds
                ["AW_HEAVY_LOCK_HELD"] = "1",
            });
        }
    }
}
