using System.Globalization;
using System.Runtime.InteropServices;
using Aw.Kernel;
using Aw.Sindri.Core.CardContracts.Settings;

namespace Aw.Sindri.Core.FixProofs;

/// <summary>Compares the samples of the base and of the head by their medians.</summary>
public static class PairedBenchmarkEvaluator
{
    /// <summary>Judges every value of the benchmark.</summary>
    /// <param name="run">The samples.</param>
    /// <param name="config">The noise floor and the limits.</param>
    /// <returns>An outcome for each value, SND-PROOF-009 when one got worse, or SND-PROOF-011 when the samples say nothing.</returns>
    public static Result<ProofPackContent> Evaluate(PairedBenchmarkRun run, ProofBenchmarkConfig config)
    {
        ArgumentNullException.ThrowIfNull(run);
        ArgumentNullException.ThrowIfNull(config);
        if (run.Base.Count == 0 || run.Base.Count != run.Head.Count || run.Base[0].Count == 0
            || !run.Base.Concat(run.Head).All(r => SameValues(run.Base[0], r)))
        {
            return SindriErrors.ProofToolError.With("The runs of the benchmark don't measure the same values, so they can't be compared");
        }

        List<ProofOutcome> outcomes = [];
        foreach (var value in run.Base[0])
        {
            var judged = Judge(value, Side.Of(run.Base, value.Metric), Side.Of(run.Head, value.Metric), config);
            if (judged.IsError)
            {
                return judged.Error;
            }

            outcomes.Add(judged.Value);
        }

        var checkedOnes = ProofOutcomeJson.Checked(outcomes);
        return checkedOnes.IsError ? checkedOnes.Error : new ProofPackContent(checkedOnes.Value, NeedsSubjective: false);
    }

    private static bool SameValues(IReadOnlyList<ProofBenchmarkSample> first, IReadOnlyList<ProofBenchmarkSample> other) =>
        first.Count == other.Count
            && first.All(f => other.Any(o => o.Metric == f.Metric && o.Unit == f.Unit && o.LowerIsBetter == f.LowerIsBetter && double.IsFinite(o.Value)));

    private static Result<ProofOutcome> Judge(ProofBenchmarkSample value, Side before, Side after, ProofBenchmarkConfig config)
    {
        var noise = Math.Max(before.Spread, after.Spread);
        if (noise > config.MaxNoiseIqrPercent)
        {
            return SindriErrors.ProofToolError.With(string.Create(
                CultureInfo.InvariantCulture,
                $"'{value.Metric}' varied by {noise:0.0}% between runs of one commit (limit {config.MaxNoiseIqrPercent:0.0}%): the computer was too busy"));
        }

        // why: any change from 0 is larger than every limit in percent
        var delta = after.Median == before.Median ? 0
            : before.Median == 0 ? Math.Sign(after.Median) * double.PositiveInfinity
            : (after.Median - before.Median) / Math.Abs(before.Median) * 100;
        var better = value.LowerIsBetter ? -delta : delta;
        var measured = better > config.NoiseFloorPercent;
        var change = Math.Abs(delta) > 999_999 ? (delta > 0 ? "+" : "-") + ">999999%" : string.Create(CultureInfo.InvariantCulture, $"{delta:+0.0;-0.0;0.0}%");
        return new ProofOutcome(
            value.Headline, value.Metric, Number(before.Median), Number(after.Median),
            measured || Math.Abs(delta) > config.NoiseFloorPercent ? change
                : string.Create(CultureInfo.InvariantCulture, $"{change} (±{config.NoiseFloorPercent:0.0}%)"),
            "pack.json", ProofOutcomeKind.Objective, measured ? ProofOutcomeShape.MetricDelta : ProofOutcomeShape.Invariant, value.Unit,
            Improved: better >= -(config.NoiseFloorPercent + config.MaxRegressionPercent));
    }

    private static string Number(double value) => value.ToString("G6", CultureInfo.InvariantCulture);

    [StructLayout(LayoutKind.Auto)]
    private readonly record struct Side(double Median, double Spread)
    {
        internal static Side Of(IReadOnlyList<IReadOnlyList<ProofBenchmarkSample>> runs, string metric)
        {
            double[] sorted = [.. runs.Select(r => r.First(s => s.Metric == metric).Value).Order()];
            var median = At(sorted, 0.5);
            var range = At(sorted, 0.75) - At(sorted, 0.25);
            return new Side(median, range == 0 ? 0 : median == 0 ? double.PositiveInfinity : range / Math.Abs(median) * 100);
        }

        // the value at a share of the sorted list, between its two neighbours
        private static double At(double[] sorted, double share)
        {
            var place = (sorted.Length - 1) * share;
            var low = (int)place;
            return low + 1 == sorted.Length ? sorted[low] : sorted[low] + ((sorted[low + 1] - sorted[low]) * (place - low));
        }
    }
}
