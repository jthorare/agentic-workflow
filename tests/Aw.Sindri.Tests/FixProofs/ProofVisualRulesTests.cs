using System.Globalization;
using System.Text.Json;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.CardContracts.Settings;
using Aw.Sindri.Core.FixProofs;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Tests.FixProofs;

[Lane(TestLane.Unit)]
public sealed class ProofVisualRulesTests
{
    private static readonly string _head = new('b', 40);

    [Theory]
    [InlineData("0.68", 0, "looks-right", null, true)]
    [InlineData("null", 0, "looks-right", null, true)]
    [InlineData("0", 0, "unchanged", null, false)]
    [InlineData("0.1", 0, "unchecked", "SND-PROOF-011", false)]
    [InlineData("0.1", 2, "looks-right", "SND-PROOF-009", false)]
    [InlineData("0.1", 0, "looks-off", "SND-PROOF-009", false)]
    [InlineData("0.1", 0, "sloppy", "SND-PROOF-009", false)]
    [InlineData("1.1", 0, "looks-right", "SND-PROOF-008", false)]
    [InlineData("0.1", -1, "looks-right", "SND-PROOF-008", false)]
    [InlineData("0.1", 0, "fine", "SND-PROOF-008", false)]
    public void A_redesign_passes_and_waits_for_a_person_and_only_a_wrong_screen_is_the_changes_fault(string diff, int lint, string verdict, string? code, bool looks)
    {
        var read = Extract($$"""[{"baselineKey":"home","diffScore":{{diff}},"pageLintCount":{{lint.ToString(CultureInfo.InvariantCulture)}},"judgeVerdict":"{{verdict}}"}]""");

        Assert.Equal(code, read.IsError ? read.Error.Code : null);
        Assert.Equal(looks, read.IsSuccess && read.Value.NeedsSubjective);
    }

    [Theory]
    [InlineData("[]")]
    [InlineData("{}")]
    [InlineData("[{\"baselineKey\":\"../home\",\"pageLintCount\":0,\"judgeVerdict\":\"unchanged\"}]")]
    public void A_list_of_screens_that_can_not_be_read_proves_nothing(string visuals) => Assert.Equal("SND-PROOF-008", Extract(visuals).Error.Code);

    [Fact]
    public void Each_screen_has_a_name_of_its_own_and_there_are_at_most_eight()
    {
        static string Screens(IEnumerable<string> names) =>
            "[" + string.Join(',', names.Select(static n => $$"""{"baselineKey":"{{n}}","diffScore":0,"pageLintCount":0,"judgeVerdict":"unchanged"}""")) + "]";

        Assert.Equal(8, Extract(Screens(Enumerable.Range(1, 8).Select(static i => "s" + (char)('a' + i)))).Value.Visuals.Count);
        Assert.Equal("SND-PROOF-008", Extract(Screens(Enumerable.Range(1, 9).Select(static i => "s" + (char)('a' + i)))).Error.Code);
        Assert.Equal("SND-PROOF-008", Extract(Screens(["home", "home"])).Error.Code);
    }

    [Theory]
    [InlineData("Acme/Api", "acme--api")]
    [InlineData("acme/../api", null)]
    [InlineData("acme", null)]
    [InlineData("acme/..", null)]
    [InlineData("acme/api\n", null)]
    public void A_repository_has_one_folder_name(string repo, string? slug) => Assert.Equal(slug, ProofVisualRules.RepoSlug(repo));

    [Theory]
    [InlineData("LD_PRELOAD", false)]
    [InlineData("DYLD_INSERT_LIBRARIES", false)]
    [InlineData("NODE_OPTIONS", false)]
    [InlineData("API_URL", true)]
    public void A_variable_that_loads_code_into_the_command_can_not_be_allowed(string name, bool valid) =>
        Assert.Equal(valid, new ProofRunnerConfig(["true"], ProofRunnerMode.CliStdout, AllowedEnvKeys: [name]).IsValid());

    [Theory]
    [InlineData(ProofRunnerMode.CliStdout, null, ProofPolicyMode.InvariantOnly)]
    [InlineData(ProofRunnerMode.UiEvidencePack, null, ProofPolicyMode.InvariantOnly)]
    [InlineData(ProofRunnerMode.PairedBenchmark, null, ProofPolicyMode.MetricDelta)]
    [InlineData(ProofRunnerMode.PairedBenchmark, ProofPolicyMode.InvariantOnly, ProofPolicyMode.InvariantOnly)]
    public void A_benchmark_asks_for_a_better_value_unless_the_board_says_otherwise(ProofRunnerMode mode, ProofPolicyMode? board, ProofPolicyMode asks) =>
        Assert.Equal(asks, new ProofRunnerConfig(["true"], mode) { DefaultPolicy = board }.EffectiveDefaultPolicy());

    [Fact]
    public void A_board_or_a_benchmark_out_of_range_is_refused()
    {
        var runner = new ProofRunnerConfig(["true"], ProofRunnerMode.PairedBenchmark);

        Assert.True((runner with { Benchmark = new ProofBenchmarkConfig() }).IsValid());
        Assert.False((runner with { Benchmark = new ProofBenchmarkConfig(NoiseFloorPercent: double.NaN) }).IsValid());
        Assert.False((runner with { Benchmark = new ProofBenchmarkConfig(Samples: 2) }).IsValid());
        Assert.False((runner with { DefaultPolicy = ProofPolicyMode.Exempt }).IsValid());
    }

    private static Kernel.Result<ProofPackContent> Extract(string visuals)
    {
#pragma warning disable MA0136 // a raw string with line ends is the readable form of this JSON
        var pack = $$"""
            {"schema":"evidence-pack/v1","card_id":"crd-a","head":"{{_head}}","verdict":"PASS","visuals":{{visuals}},
             "outcomes":[{"headline":"Home","metric":"screen","before":"old","after":"new","delta":"","shape":"invariant"}]}
            """;
#pragma warning restore MA0136
        _ = JsonDocument.Parse(pack);
        return PackOutcomeExtractor.Extract(System.Text.Encoding.UTF8.GetBytes(pack), BoardCardId.From("crd-a"), _head);
    }
}
