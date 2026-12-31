using Aw.Sindri.Core.FixProofs;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Text;

namespace Aw.Sindri.Tests.FixProofs;

[Trait("Lane", "unit")]
public sealed class ProofOutcomeTests
{
    private static readonly ProofOutcome _metric = new("AGENTS.md shrank", "Size", "65.8", "9.4", "-86%", "pack.json", ProofOutcomeKind.Objective, Unit: "KB");

    [Fact]
    public void FixProof_defaults_to_a_check_with_empty_outcomes()
    {
        var proof = Proof();
        Assert.Empty(proof.Outcomes);
        Assert.Equal(ProofKind.FixCheck, proof.Kind);
        Assert.Equal(ProofAge.CheckChanged, proof.AgeAt("pack", "new"));
        var pack = proof with { Kind = ProofKind.VerificationPack, PackDigest = "pack" };
        Assert.Equal(ProofAge.Current, pack.AgeAt("pack", "new"));
        Assert.Equal(ProofAge.CheckChanged, pack.AgeAt("check", "new"));
        Assert.Equal(ProofAge.Current, pack.AgeAt(checkHash: null, "squash", terminalProven: true));
    }

    [Theory]
    [InlineData(39, false)]
    [InlineData(40, true)]
    [InlineData(41, false)]
    [InlineData(64, true)]
    public void Proof_commits_accept_both_full_git_hash_formats(int length, bool valid) =>
        Assert.Equal(valid, FixProof.IsCommit(new string('b', length)));

    [Fact]
    public void Caps_apply_to_every_field_and_both_shapes()
    {
        var full = _metric with
        {
            Headline = new string('a', 140),
            Metric = new string('a', 64),
            Before = new string('a', 40),
            After = new string('a', 40),
            Delta = new string('a', 32),
            Unit = new string('a', 16),
            EvidenceRef = new string('a', 300),
        };
        Assert.True(ProofOutcomeRules.Valid([.. Enumerable.Repeat(full, 8)]));
        Assert.False(ProofOutcomeRules.Valid([.. Enumerable.Repeat(full, 9)]));
        Assert.True(ProofOutcomeRules.Valid([_metric with { Before = "exit 2", After = "exit 0", Shape = ProofOutcomeShape.Invariant, Delta = "" }]));
        ProofOutcome[] invalid =
        [
            full with { Headline = full.Headline + "x" }, full with { Metric = full.Metric + "x" }, full with { Before = full.Before + "x" },
            full with { After = full.After + "x" }, full with { Delta = full.Delta + "x" }, full with { Unit = full.Unit + "x" },
            full with { EvidenceRef = full.EvidenceRef + "x" }, full with { Headline = "new\nline" }, full with { Before = "" },
        ];
        Assert.All(invalid, static outcome => Assert.False(ProofOutcomeRules.Valid([outcome])));
    }

    [Theory]
    [InlineData("https://bad")]
    [InlineData("file:bad")]
    [InlineData("../bad")]
    [InlineData("root/../bad")]
    [InlineData("root\\..\\bad")]
    [InlineData("~/bad")]
    [InlineData("\\\\server\\share")]
    [InlineData("/bad")]
    [InlineData("bad\0path")]
    public void Evidence_is_relative_and_local(string path) => Assert.False(ProofOutcomeRules.Valid([_metric with { EvidenceRef = path }]));

    [Fact]
    public void Scrubbing_reaches_all_seven_fields()
    {
        var proof = Proof() with { Outcomes = [_metric] };
        var scrubbed = Assert.Single(ProofOutcomeRules.Scrub(proof, new Scrubber()).Outcomes);
        Assert.Equal(new ProofOutcome("safe", "safe", "safe", "safe", "safe", "safe", ProofOutcomeKind.Objective, Unit: "safe"), scrubbed);
    }

    private static FixProof Proof() => new(BoardCardId.From("crd-test"), "check", "old", "new", DateTimeOffset.UnixEpoch, ProofVerdict.Fixed, "fixed", [], []);

    private sealed class Scrubber : ITextScrubber
    {
        public string Scrub(string text) => "safe";
    }
}
