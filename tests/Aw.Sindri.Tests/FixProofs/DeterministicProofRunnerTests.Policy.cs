using System.Security.Cryptography;
using Aw.Kernel;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.CardContracts.Settings;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.FixProofs;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Remote;
using Aw.Sindri.Features.Boards.FixProofs;
using Aw.Sindri.Infrastructure.FixProofs;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.FixProofs;

/// <summary>What the owner asks of one card's proof, and the new pictures a person accepts.</summary>
public sealed partial class DeterministicProofRunnerTests
{
    private const string Invariant = """SINDRI_PROOF_OUTCOME_JSON:{"headline":"Tests","metric":"suite","before":"green","after":"green","shape":"invariant"}""";

    private const string Reason = "Only the docs change here";

    private static readonly byte[] _png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 7];

    [Fact]
    public async Task A_card_that_asks_for_a_better_value_is_not_proven_by_an_invariant_also_not_by_an_older_proof()
    {
        var card = await Card();
        _commands.Answer = _commands.Answer with { Stdout = Invariant };
        Assert.True((await Prove(card)).IsSuccess);

        Assert.True((await SetPolicy(card, ProofPolicyMode.MetricDelta)).IsSuccess);

        Assert.Contains("measured value", BoardCardProofSummary.MergeProblem((await _rig.Row(card)).ProofSummary, _head, automatic: false, (await _rig.Row(card)).ProofPolicy), StringComparison.Ordinal);
        var read = (await Gate().Evaluate(card, _head, run: true, Token)).Value;
        Assert.Equal((false, ProofFailureKind.AssertionFailed), (read.Proven, read.FailureKind));
        Assert.Equal("SND-PROOF-012", (await Prove(card)).Error.Code);
        Assert.Equal(ProofPolicyMode.MetricDelta, _commands.Asked!.Policy);

        _commands.Answer = _commands.Answer with { Stdout = Printed };
        Assert.True((await Gate().Evaluate(card, _head, run: true, Token)).Value.Proven);
    }

    [Fact]
    public async Task An_exemption_is_for_one_commit_runs_nothing_and_still_needs_the_owners_yes()
    {
        var card = await Card();
        Assert.Equal("SND-PROOF-007", (await SetPolicy(card, ProofPolicyMode.Exempt, _pushed, Reason)).Error.Code);
        Assert.True((await SetPolicy(card, ProofPolicyMode.Exempt, _head, Reason)).IsSuccess);

        var read = (await Gate().Evaluate(card, _head, run: true, Token)).Value;

        Assert.Equal((true, true, ProofSources.OwnerExempt), (read.Proven, read.NeedsSubjective, read.Provenance));
        Assert.Contains(Reason, read.Reason, StringComparison.Ordinal);
        Assert.Null(_commands.Asked);
        Assert.Equal("SND-PROOF-012", (await Prove(card)).Error.Code);
        var policy = (await _rig.Row(card)).ProofPolicy;
        Assert.NotNull(BoardCardProofSummary.MergeProblem(proof: null, _head, automatic: true, policy));
        Assert.Null(BoardCardProofSummary.MergeProblem(proof: null, _head, automatic: false, policy));

        _pull.HeadSha = _pushed;
        var after = (await Gate().Evaluate(card, head: null, run: true, Token)).Value;
        Assert.Equal((false, ProofFailureKind.MissingProof), (after.Proven, after.FailureKind));
        Assert.NotNull(BoardCardProofSummary.MergeProblem(proof: null, _pushed, automatic: false, policy));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("  too short ")]
    [InlineData("a reason \u202E with a hidden turn")]
    [InlineData("a reason\non two lines")]
    public async Task An_exemption_needs_a_plain_reason(string? reason)
    {
        var card = await Card();

        Assert.Equal("SND-CLI-003", (await SetPolicy(card, ProofPolicyMode.Exempt, _head, reason)).Error.Code);
        Assert.Null((await _rig.Row(card)).ProofPolicy);
    }

    [Fact]
    public async Task Only_the_owner_at_this_computer_says_what_a_proof_has_to_show()
    {
        var card = await Card();

        foreach (var caller in new[] { A.Caller().Session().Build(), A.Caller().Mate().Build(), Phone() })
        {
            Assert.Equal("SND-AUTH-002", (await SetPolicy(card, ProofPolicyMode.InvariantOnly, caller: caller)).Error.Code);
        }

        Assert.False(RemoteScope.Allows(ActionId.From("SetCardProofPolicy")));
        Assert.True(RemoteScope.Allows(ActionId.From("AcceptProofBaseline")));
    }

    [Fact]
    public async Task A_person_accepts_the_very_picture_that_was_proven_once()
    {
        var card = await CardWithNewScreen();
        var summary = (await _rig.Row(card)).ProofSummary!;
        Assert.True(summary.NeedsSubjectiveSignoff);
        Assert.Equal(["home"], summary.VisualBaselines!.Where(static v => v.CanAccept()).Select(static v => v.BaselineKey), StringComparer.Ordinal);

        Assert.Equal("SND-AUTH-002", (await Accept(card, caller: A.Caller().Session().Build())).Error.Code);
        Assert.Equal("SND-AUTH-002", (await Accept(card, caller: A.Caller().Mate().Build())).Error.Code);
        Assert.Equal("SND-PROOF-007", (await Accept(card, head: _pushed)).Error.Code);
        Assert.Equal("SND-PROOF-013", (await Accept(card, key: "menu")).Error.Code);
        Assert.Equal(["home"], (await Accept(card, caller: Phone())).Value.Accepted, StringComparer.Ordinal);

        Assert.Equal(_png, await File.ReadAllBytesAsync(Path.Combine(_home.Path, "proofs", "baselines", "acme--api", "home.png"), Token));
        var accepted = (await _rig.Row(card)).ProofSummary!.VisualBaselines!.Single(static v => v.BaselineKey == "home");
        Assert.Equal(Convert.ToHexStringLower(SHA256.HashData(_png)), accepted.BaselineSha256);
        _ = Assert.NotNull(accepted.AcceptedAt);
        Assert.Equal("SND-PROOF-013", (await Accept(card)).Error.Code);
    }

    [Fact]
    public async Task A_picture_that_was_changed_after_the_proof_is_refused()
    {
        var card = await CardWithNewScreen();
        await File.WriteAllBytesAsync(Path.Combine(_home.Path, "proofs", "cards", card.Value, "visual-home-after.png"), [.. _png, 8], Token);

        Assert.Equal("SND-PROOF-007", (await Accept(card)).Error.Code);
        Assert.False(Directory.Exists(Path.Combine(_home.Path, "proofs", "baselines")));
    }

    private static CallerContext Phone() =>
        A.Caller().Human().Build() with { Class = CallerClass.RemoteHuman, RemoteDevice = DeviceId.From("dev_" + new string('1', 32)) };

    private async Task<BoardCardId> CardWithNewScreen()
    {
        var card = await Card();
        await _rig.H.Record(EventTypes.BoardSettingsUpdated, new BoardSettingsUpdated(_board, ProofRunner: new ProofRunnerConfig(["ui-evidence"], ProofRunnerMode.UiEvidencePack)), "test.runner:ui");
        await _rig.H.Boards.CatchUp();
        var pack = Pack(card).Replace("\"outcomes\"", """
            "visuals":[{"baselineKey":"home","diffScore":null,"pageLintCount":0,"judgeVerdict":"looks-right"},{"baselineKey":"menu","diffScore":0,"pageLintCount":0,"judgeVerdict":"unchanged"}],"outcomes"
            """, StringComparison.Ordinal);
        _commands.Answer = _commands.Answer with
        {
            Pack = System.Text.Encoding.UTF8.GetBytes(pack),
            Visuals = new Dictionary<(ProofSide, string), ReadOnlyMemory<byte>> { [(ProofSide.New, "home")] = _png, [(ProofSide.New, "menu")] = _png },
        };
        var proven = await Prove(card);
        Assert.True(proven.IsSuccess, proven.IsError ? proven.Error.Message : string.Empty);
        await _rig.H.Boards.CatchUp();
        return card;
    }

    private async Task<Result<SetCardProofPolicyResponse>> SetPolicy(BoardCardId card, ProofPolicyMode mode, string? head = null, string? reason = null, CallerContext? caller = null)
    {
        var slice = _rig.H.Boards.Slice;
        using var entered = slice.Callers.Enter(caller ?? A.Caller().Human().Build());
        var set = await new SetCardProofPolicyService(slice.Callers, _rig.H.Cards(), Targets(), _rig.Gate, Ledger())
            .Handle(new SetCardProofPolicyRequest(card.Value, mode, head, reason), Token);
        await _rig.H.Boards.CatchUp();
        return set;
    }

    private async Task<Result<AcceptProofBaselineResponse>> Accept(BoardCardId card, string? head = null, string? key = null, CallerContext? caller = null)
    {
        var slice = _rig.H.Boards.Slice;
        using var entered = slice.Callers.Enter(caller ?? A.Caller().Human().Build());
        var accepted = await new AcceptProofBaselineService(slice.Callers, Store, new FileProofBaselines(new FakeSindriHome(_home.Path)), _rig.Gate, Ledger())
            .Handle(new AcceptProofBaselineRequest(card.Value, head ?? _head, key, AcceptAll: key is null), Token);
        await _rig.H.Boards.CatchUp();
        return accepted;
    }

    private BoardProofLedger Ledger() => new(_rig.H.Boards.Slice.Store, _rig.H.Boards.Slice.Held, _rig.H.Boards.Slice.Events);
}
