using Aw.Kernel.Testing;
using Aw.Sindri.Core.CardContracts.Settings;
using Aw.Sindri.Core.FixProofs;

namespace Aw.Sindri.Tests.FixProofs;

[Lane(TestLane.Unit)]
public sealed class PairedBenchmarkEvaluatorTests
{
    private static readonly double[] _steady = [100, 101, 99, 100, 102];

    private static readonly ProofBenchmarkConfig _config = new();

    [Theory]
    [InlineData(0.5, true, ProofOutcomeShape.MetricDelta, "-50.0%")]
    [InlineData(1.03, true, ProofOutcomeShape.Invariant, "+3.0% (±5.0%)")]
    [InlineData(2, false, ProofOutcomeShape.MetricDelta, "+100.0%")]
    public void A_change_counts_only_when_it_is_larger_than_the_noise_and_to_the_better_side(double factor, bool lowerIsBetter, ProofOutcomeShape shape, string delta)
    {
        var content = PairedBenchmarkEvaluator.Evaluate(Pair(_steady, [.. _steady.Select(v => v * factor)], lowerIsBetter), _config).Value;

        var outcome = Assert.Single(content.Outcomes);
        Assert.Equal((shape, delta, true), (outcome.Shape, outcome.Delta, outcome.Improved));
        Assert.True(ProofOutcomeRules.Valid(content.Outcomes));
        Assert.Equal(shape == ProofOutcomeShape.MetricDelta, ProofPolicies.Problem(content, ProofPolicyMode.MetricDelta) is null);
        Assert.Null(ProofPolicies.Problem(content, ProofPolicyMode.InvariantOnly));
    }

    [Theory]
    [InlineData(1.2, true)]
    [InlineData(0.8, false)]
    public void A_value_that_got_worse_is_the_changes_fault(double factor, bool lowerIsBetter) =>
        Assert.Equal("SND-PROOF-009", PairedBenchmarkEvaluator.Evaluate(Pair(_steady, [.. _steady.Select(v => v * factor)], lowerIsBetter), _config).Error.Code);

    [Fact]
    public void A_computer_that_was_too_busy_to_measure_is_nobodys_fault()
    {
        var noisy = PairedBenchmarkEvaluator.Evaluate(Pair(_steady, [100, 300, 90, 250, 120], lowerIsBetter: true), _config);

        Assert.Equal("SND-PROOF-011", noisy.Error.Code);
    }

    [Theory]
    [InlineData(0, null)]
    [InlineData(5, "SND-PROOF-009")]
    public void A_value_that_was_0_passes_only_while_it_stays_0(double after, string? code)
    {
        var judged = PairedBenchmarkEvaluator.Evaluate(Pair([0, 0, 0], [after, after, after], lowerIsBetter: true), _config);

        Assert.Equal(code, judged.IsError ? judged.Error.Code : null);
    }

    [Fact]
    public void Sides_that_measure_different_values_can_not_be_compared()
    {
        var other = Pair(_steady, _steady, lowerIsBetter: true) with { Head = [.. _steady.Select(static v => (IReadOnlyList<ProofBenchmarkSample>)[new("p99", v, LowerIsBetter: true, "ms", "p99")])] };

        Assert.Equal("SND-PROOF-011", PairedBenchmarkEvaluator.Evaluate(other, _config).Error.Code);
    }

    [Theory]
    [InlineData("""{"metric":"p95","value":12.5,"direction":"lowerIsBetter","unit":"ms"}""", true)]
    [InlineData("""{"metric":"p95","value":12.5}""", false)]
    [InlineData("""{"metric":"p95","value":"12","direction":"lowerIsBetter"}""", false)]
    [InlineData("""{"metric":"p95","value":NaN,"direction":"lowerIsBetter"}""", false)]
    [InlineData("""{"metric":"p95","value":1e999,"direction":"lowerIsBetter"}""", false)]
    [InlineData("""{"metric":"p 95","value":1,"direction":"lowerIsBetter"}""", false)]
    [InlineData("not json", false)]
    public void A_sample_line_has_a_name_a_number_and_a_direction(string json, bool reads) =>
        Assert.Equal(reads, BenchmarkSampleLines.Read("noise\n" + BenchmarkSampleLines.Marker + json).IsSuccess);

    [Fact]
    public void A_run_prints_each_value_once_and_at_least_one()
    {
        const string Line = BenchmarkSampleLines.Marker + """{"metric":"p95","value":1,"direction":"lowerIsBetter"}""";

        Assert.True(BenchmarkSampleLines.Read(Line).IsSuccess);
        Assert.Equal("SND-PROOF-011", BenchmarkSampleLines.Read(Line + "\n" + Line).Error.Code);
        Assert.Equal("SND-PROOF-011", BenchmarkSampleLines.Read("all good\n").Error.Code);
    }

    private static PairedBenchmarkRun Pair(double[] before, double[] after, bool lowerIsBetter)
    {
        return new(Side(before), Side(after));

        IReadOnlyList<IReadOnlyList<ProofBenchmarkSample>> Side(double[] values) =>
            [.. values.Select(v => (IReadOnlyList<ProofBenchmarkSample>)[new("p95", v, lowerIsBetter, "ms", "Checkout p95")])];
    }
}
