using Aw.Packets.App.Features.FreezeLinePacket;
using Aw.Packets.Core.Checks;
using Aw.Packets.Core.Kinds;
using Aw.Packets.Core.Kinds.Line;
using Aw.Packets.Core.Model;
using Aw.Packets.Testing;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Packets.Tests.Line;

/// <summary>
/// PKT-PRF-009: an evidence ref that points inside the proof pack ('app-run/', 'evidence/') names a file of the pack whose
/// bytes still hash to the recorded sha256. validate and freeze run the same inspector, so both refuse a tampered artifact.
/// </summary>
public sealed class ProofEvidenceTests
{
    private const string Rule = "PKT-PRF-009";
    private static readonly PacketKind _proof = PacketKinds.Proof;

    private static string WithEvidence(string path, string sha) =>
        "{ \"schemaVersion\": 1, \"parent\": \"" + LinePacketBuilder.OtherHash + "\", \"items\": [{ \"id\": \"AC-1\", \"text\": \"The link expires.\", \"status\": \"passing\", " +
        "\"evidence\": [{ \"kind\": \"screenshot\", \"path\": \"" + System.Text.Json.JsonEncodedText.Encode(path).ToString() + "\", \"sha256\": \"" + sha + "\", \"commit\": \"" + PacketBuilder.BaseSha + "\", \"at\": \"2026-10-16T09:00:00Z\" }] }] }\n";

    private static List<CheckResult> Failures(IEnumerable<CheckResult> checks) => [.. checks.Where(static c => c.Rule == Rule && c.State == CheckState.Fail)];

    [Fact, Trait("Lane", "unit")]
    public async Task The_gold_proof_pack_resolves_its_evidence()
    {
        var checks = await LineChecksTests.Run(_proof, A.LinePacket(_proof).Build());

        Assert.Equal(CheckState.Pass, Assert.Single(checks, static c => c.Rule == Rule).State);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_tampered_artifact_fails_with_both_hashes_named()
    {
        var checks = await LineChecksTests.Run(_proof, A.LinePacket(_proof).With("evidence/shot.txt", "edited after the run\n").Build());

        var failure = Assert.Single(Failures(checks));
        Assert.Equal("acceptance.json items[0].evidence[0]", failure.Subject);
        Assert.Contains(LinePacketBuilder.FileHash("shot\n"u8.ToArray()), failure.Message, StringComparison.Ordinal);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("evidence/missing.png")]
    [InlineData("app-run/../../secrets.txt")]
    [InlineData("evidence/")]
    [InlineData("./evidence/shot.txt")]
    [InlineData("evidence/./shot.txt")]
    [InlineData("Evidence/shot.txt")]
    [InlineData("APP-RUN/run.txt")]
    [InlineData("evidence\\shot.txt")]
    [InlineData("/abs/evidence/shot.txt")]
    [InlineData("C:/evidence/shot.txt")]
    [InlineData("evidence//shot.txt")]
    [InlineData("evidence/shot.txt\u0000")]
    [InlineData("evidence/shot.txt ")]
    [InlineData("evidence/shot.txt.")]
    [InlineData("runs/../evidence/shot.txt")]
    public async Task An_in_pack_path_that_is_not_a_file_of_the_pack_fails(string path)
    {
        var checks = await LineChecksTests.Run(_proof, A.LinePacket(_proof).With("acceptance.json", WithEvidence(path, LinePacketBuilder.Hash)).Build());

        Assert.Equal("acceptance.json items[0].evidence[0]", Assert.Single(Failures(checks)).Subject);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Evidence_outside_the_pack_is_left_to_the_project_proof_reader()
    {
        var checks = await LineChecksTests.Run(_proof, A.LinePacket(_proof).With("acceptance.json", WithEvidence("runs/ui-evidence/shot.png", LinePacketBuilder.Hash)).Build());

        Assert.Empty(Failures(checks));
        Assert.Contains("outside the pack", Assert.Single(checks, static c => c.Rule == Rule).Message, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task FreezeMatchesValidation_a_tampered_artifact_is_refused_by_freeze_and_a_valid_pack_freezes()
    {
        var source = new InMemoryLinePacketSource()
            .With("bad", A.LinePacket(_proof).With("evidence/shot.txt", "edited after the run\n").Build())
            .With("good", A.LinePacket(_proof).Build());
        var freeze = new FreezeLinePacketService(new LinePacketInspector(source, new InMemoryRepoSnapshot().With(PacketBuilder.BaseSha, PacketBuilder.BaseFiles), PacketFiles.Json), new InMemoryFreezeLog(), new FakeTimeProvider(DateTimeOffset.UnixEpoch));

        var bad = await freeze.Handle(new FreezeLinePacketRequest("proof", "bad", RepoDirectory: null, By: FreezeBy.Machine), CancellationToken.None);
        var good = await freeze.Handle(new FreezeLinePacketRequest("proof", "good", RepoDirectory: null, By: FreezeBy.Machine), CancellationToken.None);

        Assert.False(bad.Value.Frozen);
        Assert.NotEmpty(Failures(bad.Value.Checks));
        Assert.True(good.Value.Frozen, string.Join("; ", good.Value.Checks.Where(static c => c.State == CheckState.Fail).Select(static c => c.Rule + " " + c.Message)));
    }
}
