using System.Text;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.FixProofs;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Tests.FixProofs;

/// <summary>What a proof command may say, printed or in a pack.</summary>
[Lane(TestLane.Unit)]
public sealed class ProofOutputTests
{
    private const string Line = """SINDRI_PROOF_OUTCOME_JSON:{"headline":"Bundle is smaller","metric":"KB","before":"65.8","after":"9.4","delta":"-86%"}""";

    private static readonly BoardCardId _card = BoardCardId.From("crd-a");
    private static readonly string _head = new('a', 40);

    [Fact]
    public void Printed_outcomes_count_only_when_the_command_ended_with_0()
    {
        var passed = StdoutOutcomeParser.Parse(0, "building...\n  " + Line + "\ndone\n");

        Assert.Equal(("65.8", "9.4", ProofOutcomeKind.Objective), (passed.Value.Outcomes[0].Before, passed.Value.Outcomes[0].After, passed.Value.Outcomes[0].Kind));
    }

    [Theory]
    [InlineData(2, "SND-PROOF-009")]
    [InlineData(1, "SND-PROOF-011")]
    [InlineData(4, "SND-PROOF-011")]
    [InlineData(75, "SND-PROOF-011")]
    [InlineData(127, "SND-PROOF-011")]
    public void Only_exit_2_says_that_the_change_failed_its_proof(int exit, string code) => Assert.Equal(code, StdoutOutcomeParser.Parse(exit, Line).Error.Code);

    [Fact]
    public void A_failed_proof_says_what_it_printed_about_the_failure()
    {
        const string Failure = """SINDRI_PROOF_FAILURE_JSON:{"metric":"p95","expected":"< 200 ms","actual":"340 ms","summary":"Checkout got slower"}""";

        var message = StdoutOutcomeParser.Parse(2, "building\n" + Failure + "\nSINDRI_PROOF_FAILURE_JSON:{\nSINDRI_PROOF_FAILURE_JSON:{\"summary\":7}\n").Error.Message;

        Assert.EndsWith("p95: Checkout got slower (expected < 200 ms, got 340 ms)", message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_value_that_got_worse_and_a_pack_that_says_fail_are_failed_proofs_and_not_broken_ones()
    {
        var worse = StdoutOutcomeParser.Parse(0, """SINDRI_PROOF_OUTCOME_JSON:{"headline":"Slower","metric":"ms","before":"10","after":"90","delta":"+80","improved":false}""");
        var pack = PackOutcomeExtractor.Write(_card, _head, StdoutOutcomeParser.Parse(0, Line).Value);

        Assert.Equal("SND-PROOF-009", worse.Error.Code);
        Assert.Equal("SND-PROOF-009", PackOutcomeExtractor.Extract(Changed(pack, "PASS", "FAIL"), _card, _head).Error.Code);
    }

    [Theory]
    [InlineData("all good")]
    [InlineData("SINDRI_PROOF_OUTCOME_JSON:{")]
    [InlineData("""SINDRI_PROOF_OUTCOME_JSON:{"headline":"Looks nicer","metric":"Look","before":"a","after":"b","delta":"c","kind":"subjective"}""")]
    [InlineData("""SINDRI_PROOF_OUTCOME_JSON:{"headline":"Size","metric":"KB","before":65.8,"after":"9.4","delta":"-86%"}""")]
    public void A_command_whose_outcomes_cannot_be_used_is_refused(string stdout) => Assert.Equal("SND-PROOF-008", StdoutOutcomeParser.Parse(0, stdout).Error.Code);

    [Fact]
    public void Too_many_outcome_lines_are_refused_and_only_the_end_of_a_long_output_is_read()
    {
        Assert.True(StdoutOutcomeParser.Parse(0, string.Join('\n', Enumerable.Repeat(Line, StdoutOutcomeParser.MaxLines + 1))).IsError);
        Assert.True(StdoutOutcomeParser.Parse(0, Line + "\n" + new string('x', StdoutOutcomeParser.MaxCharacters)).IsError);
        Assert.True(StdoutOutcomeParser.Parse(0, new string('x', StdoutOutcomeParser.MaxCharacters) + "\n" + Line).IsSuccess);
    }

    [Fact]
    public void A_written_pack_reads_back_for_its_own_card_and_commit_only()
    {
        var pack = PackOutcomeExtractor.Write(_card, _head, StdoutOutcomeParser.Parse(0, Line).Value);

        Assert.Equal("9.4", PackOutcomeExtractor.Extract(pack, _card, _head).Value.Outcomes[0].After);
        Assert.Equal("SND-PROOF-007", PackOutcomeExtractor.Extract(pack, BoardCardId.From("crd-b"), _head).Error.Code);
        Assert.Equal("SND-PROOF-007", PackOutcomeExtractor.Extract(pack, _card, new string('b', 40)).Error.Code);
        Assert.Equal("SND-PROOF-008", PackOutcomeExtractor.Extract(Changed(pack, "PASS", "WARN"), _card, _head).Error.Code);
        Assert.Equal("SND-PROOF-008", PackOutcomeExtractor.Extract(Changed(pack, "\"outcomes\"", "\"other\""), _card, _head).Error.Code);
        Assert.True(PackOutcomeExtractor.Extract(Changed(pack, "\"needs_subjective\":false", "\"needs_subjective\":true"), _card, _head).Value.NeedsSubjective);
    }

    [Fact]
    public void A_pack_that_is_too_large_or_too_deep_is_refused()
    {
        Assert.Equal("SND-PROOF-007", PackOutcomeExtractor.Extract(new byte[PackOutcomeExtractor.MaxBytes + 1], _card, _head).Error.Code);
        Assert.Equal("SND-PROOF-007", PackOutcomeExtractor.Extract(Encoding.UTF8.GetBytes(new string('[', 20) + new string(']', 20)), _card, _head).Error.Code);
    }

    private static byte[] Changed(byte[] pack, string from, string to) => Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(pack).Replace(from, to, StringComparison.Ordinal));
}
