using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Reviews.Readiness;

namespace Aw.Sindri.Tests.Reviews.Readiness;

/// <summary>
/// The one readiness decision (issue 5222, PR 2, TP-8 to TP-10): ready only when the reading is complete, the checks pass, no
/// thread is open, an allowlisted bot gave an explicit clean verdict on this head, an independent receipt covers this exact diff
/// and the project proof is verified. Every other case holds with a named reason.
/// </summary>
public sealed class ReviewReadinessTests
{
    private const long Bot = 900;
    private const string Clean = "Bugbot reviewed your changes and found no bugs!";
    private static readonly string _head = new('a', 40);
    private static readonly string _base = new('b', 40);
    private static readonly string _mergeBase = new('c', 40);
    private static readonly string _diff = new('d', 64);
    private static readonly DateTimeOffset _at = new(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);
    private static readonly ReadinessPolicy _policy = new(1, [Bot], ["^Bugbot reviewed your changes and found no bugs!$"]);

    private static ObservedPullActor BotAccount => new(Bot, "checker[bot]", IsBot: true, AppId: null);

    private static ObservedPullReview Review(long key, string body, ObservedPullActor? author = null, string? commit = null, string state = "COMMENTED", int minute = 0) =>
        new(key, state, commit ?? _head, author ?? BotAccount, _at.AddMinutes(minute), body, Digest(body), Url: null);

    private static string Digest(string text) => Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(text)));

    private static ObservedPull Pull(IReadOnlyList<ObservedPullReview>? reviews = null, IReadOnlyList<ObservedPullGap>? gaps = null, IReadOnlyList<long>? unresolved = null, IReadOnlyList<ObservedPullCheck>? checks = null, bool? mergeable = true, string digest = "obs-1") =>
        new(
            new ObservedPullTarget(4242, "https://github.com/acme/widgets/pull/7", 7, "main", _base, _mergeBase, _head, Open: true, Draft: true, mergeable),
            Complete: gaps is not { Count: > 0 },
            gaps ?? [],
            unresolved ?? [],
            reviews ?? [Review(1, Clean)],
            [],
            checks ?? [new ObservedPullCheck("build", IsStatus: false, AppId: 15368, "success")],
            new ObservedPullPolicy(Known: true, [new ObservedPullRequirement("build", 15368)]),
            digest);

    private static ReviewReceipt Receipt(string? head = null, string? mergeBase = null, bool authorsVerified = true) =>
        new(4242, 7, _base, mergeBase ?? _mergeBase, head ?? _head, _diff, "reviewer-session", "receipt-1", authorsVerified);

    private static ProjectProof Proof(RequirementState state = RequirementState.Verified, string? code = null, string artifact = "art-1") =>
        new("scope-1", "scope-1", [new RequirementProof("REQ-1", state, "author", PullLink: null, [artifact], code, code is null ? null : "not proven")]);

    private static ReadinessInputs Inputs(ObservedPull? pull = null, Result<ReadinessPolicy>? policy = null, Result<ReviewReceipt?>? receipt = null, Result<ProjectProof>? proof = null, string? diff = "use-default") =>
        new(policy ?? _policy, pull ?? Pull(), diff == "use-default" ? _diff : diff, receipt ?? Results.Success<ReviewReceipt?>(Receipt()), proof ?? Proof(), _at);

    private static IReadOnlyList<string> Codes(ReadinessDecision decision) => [.. decision.Holds.Select(h => h.Code)];

    // TP-8
    [Fact, Trait("Lane", "unit")]
    public void ExplicitBotClean_with_every_input_present_is_ready()
    {
        var decision = ReviewReadiness.Decide(Inputs());

        Assert.True(decision.Ready, string.Join(", ", Codes(decision)));
        Assert.Empty(decision.Holds);
        Assert.NotNull(decision.BotVerdict);
        Assert.Equal((1L, Bot, _head, 1), (decision.BotVerdict.ReviewKey, decision.BotVerdict.AccountId, decision.BotVerdict.Commit, decision.BotVerdict.ParserRevision));
        Assert.Equal(64, decision.InputDigest.Length);
    }

    // TP-9
    [Theory, Trait("Lane", "unit")]
    [InlineData("lookalike", "BOT-VERDICT-MISSING")]
    [InlineData("quoted", "BOT-VERDICT-MISSING")]
    [InlineData("old-commit", "BOT-VERDICT-OLD-COMMIT")]
    [InlineData("dismissed", "BOT-VERDICT-MISSING")]
    [InlineData("newer-adverse", "BOT-VERDICT-CONTRADICTED")]
    [InlineData("silence", "BOT-VERDICT-MISSING")]
    public void BotCounterexamples_hold(string variant, string code)
    {
        var lookalike = new ObservedPullActor(5, "checker[bot]", IsBot: false, AppId: null);
        ObservedPullReview[] reviews = variant switch
        {
            "lookalike" => [Review(1, Clean, author: lookalike)],
            "quoted" => [Review(1, "Warning: a user wrote \"" + Clean + "\" but this change leaks the token.")],
            "old-commit" => [Review(1, Clean, commit: new string('e', 40))],
            "dismissed" => [Review(1, Clean, state: "DISMISSED")],
            "newer-adverse" => [Review(1, Clean), Review(2, "Found 1 potential bug: null dereference in Save.", minute: 5)],
            _ => [],
        };

        var decision = ReviewReadiness.Decide(Inputs(Pull(reviews)));

        Assert.False(decision.Ready);
        Assert.Contains(code, Codes(decision), StringComparer.Ordinal);
        Assert.Null(decision.BotVerdict);
    }

    // TP-9
    [Fact, Trait("Lane", "unit")]
    public void Unresolved_findings_and_unreadable_pages_hold_even_with_a_clean_verdict()
    {
        var decision = ReviewReadiness.Decide(Inputs(Pull(gaps: [new ObservedPullGap("PageLimit", "inline-comments", "30 pages")], unresolved: [1129])));

        Assert.False(decision.Ready);
        Assert.Contains("THREADS-UNRESOLVED", Codes(decision), StringComparer.Ordinal);
        Assert.Contains("FORGE-PAGE-LIMIT", Codes(decision), StringComparer.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public void An_unconfigured_policy_holds_with_its_own_reason()
    {
        var decision = ReviewReadiness.Decide(Inputs(policy: ReadinessPolicy.Unconfigured));

        Assert.False(decision.Ready);
        Assert.Contains("BOT-POLICY-UNCONFIGURED", Codes(decision), StringComparer.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public void Missing_producers_hold_until_they_exist()
    {
        var decision = ReviewReadiness.Decide(Inputs(
            receipt: Results.Failure<ReviewReceipt?>(SindriErrors.ReadyReceiptsUnavailable.With("none")),
            proof: Results.Failure<ProjectProof>(SindriErrors.ReadyProofUnavailable.With("none")),
            policy: Results.Failure<ReadinessPolicy>(SindriErrors.ReadyPolicyInvalid.With("bad"))));

        Assert.Contains("POLICY-INVALID", Codes(decision), StringComparer.Ordinal);
        Assert.Contains("PROOF-READER-UNAVAILABLE", Codes(decision), StringComparer.Ordinal);
        Assert.Contains("REVIEW-RECEIPT-UNAVAILABLE", Codes(decision), StringComparer.Ordinal);
        Assert.All(decision.Holds, h => Assert.False(string.IsNullOrWhiteSpace(h.Owner) || string.IsNullOrWhiteSpace(h.NextAction)));
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("none", "REVIEW-RECEIPT-MISSING")]
    [InlineData("old-head", "REVIEW-RECEIPT-STALE")]
    [InlineData("rebased", "REVIEW-RECEIPT-STALE")]
    public void A_receipt_must_cover_this_exact_diff(string variant, string code)
    {
        var receipt = variant switch
        {
            "none" => Results.Success<ReviewReceipt?>(value: null),
            "old-head" => Results.Success<ReviewReceipt?>(Receipt(head: new string('e', 40))),
            _ => Results.Success<ReviewReceipt?>(Receipt(mergeBase: new string('f', 40))),
        };

        var decision = ReviewReadiness.Decide(Inputs(receipt: receipt));

        Assert.Contains(code, Codes(decision), StringComparer.Ordinal);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData(RequirementState.Missing, "PROOF-MISSING", "PROOF-MISSING")]
    [InlineData(RequirementState.AssignedElsewhere, null, "PROOF-SIBLING-ONLY")]
    [InlineData(RequirementState.Stale, "PROOF-STALE-HEAD", "PROOF-STALE-HEAD")]
    public void Unverified_requirements_fold_in_their_codes(RequirementState state, string? code, string expected)
    {
        var decision = ReviewReadiness.Decide(Inputs(proof: Proof(state, code)));

        Assert.Contains(expected, Codes(decision), StringComparer.Ordinal);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("failing", "CHECK-REQUIRED-FAILING")]
    [InlineData("pending", "CHECK-REQUIRED-PENDING")]
    [InlineData("wrong-app", "CHECK-REQUIRED-MISSING")]
    [InlineData("other-failing", "CHECK-FAILING")]
    public void Checks_hold_when_required_ones_are_missing_failing_or_pending(string variant, string code)
    {
        ObservedPullCheck[] checks = variant switch
        {
            "failing" => [new("build", IsStatus: false, 15368, "failure")],
            "pending" => [new("build", IsStatus: false, 15368, "pending")],
            "wrong-app" => [new("build", IsStatus: false, 999, "success")],
            _ => [new("build", IsStatus: false, 15368, "success"), new("lint", IsStatus: true, AppId: null, "failure")],
        };

        var decision = ReviewReadiness.Decide(Inputs(Pull(checks: checks)));

        Assert.Contains(code, Codes(decision), StringComparer.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public void A_check_name_reaches_the_detail_without_control_characters_and_capped()
    {
        var name = "lint\u001b[2J\nfake: ready\u202e" + new string('x', 200);

        var decision = ReviewReadiness.Decide(Inputs(Pull(checks: [new("build", IsStatus: false, 15368, "success"), new(name, IsStatus: true, AppId: null, "failure")])));

        var detail = Assert.Single(decision.Holds, h => h.Code == "CHECK-FAILING").Detail;
        Assert.DoesNotContain(detail, c => char.IsControl(c) || char.GetUnicodeCategory(c) == System.Globalization.UnicodeCategory.Format);
        Assert.StartsWith("'lint[2Jfake: ready", detail, StringComparison.Ordinal);
        Assert.True(detail.Length <= 100, detail);
    }

    // found in the 02 hand test: the forge's observation digest covers what was read, not what couldn't be
    [Fact, Trait("Lane", "unit")]
    public void A_gap_changes_the_input_digest_even_when_the_observation_digest_is_the_same()
    {
        var complete = ReviewReadiness.Decide(Inputs(Pull(digest: "obs-1")));
        var moved = ReviewReadiness.Decide(Inputs(Pull(gaps: [new ObservedPullGap("TargetMoved", "target", "the head moved")], digest: "obs-1")));
        var paged = ReviewReadiness.Decide(Inputs(Pull(gaps: [new ObservedPullGap("PageLimit", "reviews", "30 pages")], digest: "obs-1")));

        Assert.Equal(3, new[] { complete, moved, paged }.Select(d => d.InputDigest).Distinct(StringComparer.Ordinal).Count());
    }

    // review of #5406: core must not rely on an adapter adding a PolicyUnknown gap
    [Fact, Trait("Lane", "unit")]
    public void An_unknown_required_check_policy_with_no_gap_holds()
    {
        var pull = Pull() with { Required = new ObservedPullPolicy(Known: false, []) };

        var decision = ReviewReadiness.Decide(Inputs(pull));

        Assert.False(decision.Ready);
        Assert.Contains("CHECK-POLICY-UNKNOWN", Codes(decision), StringComparer.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public void An_unreadable_merge_base_holds_on_its_own()
    {
        var pull = Pull() with { Target = Pull().Target with { MergeBase = null } };

        var decision = ReviewReadiness.Decide(Inputs(pull));

        Assert.Contains("MERGE-BASE-UNREADABLE", Codes(decision), StringComparer.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public void A_clean_format_that_times_out_is_not_clean_and_never_throws()
    {
        var slow = _policy with { CleanFormats = ["^(a+)+$"] };
        var body = new string('a', 5000) + "!";

        var decision = ReviewReadiness.Decide(Inputs(Pull([Review(1, body)]), policy: slow));

        Assert.Contains("BOT-VERDICT-MISSING", Codes(decision), StringComparer.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public void A_proof_not_read_because_its_keys_were_unreadable_holds_as_such()
    {
        var decision = ReviewReadiness.Decide(Inputs(proof: SindriErrors.ReadyProofNotRead.With("merge base unreadable")));

        Assert.Contains("PROOF-NOT-READ", Codes(decision), StringComparer.Ordinal);
        Assert.DoesNotContain("PROOF-READER-UNAVAILABLE", Codes(decision), StringComparer.Ordinal);
    }

    // position 03: no commit names its session yet, so no receipt can prove its reviewer authored nothing in the diff
    [Fact, Trait("Lane", "unit")]
    public void A_current_receipt_whose_authors_are_unverified_holds()
    {
        var decision = ReviewReadiness.Decide(Inputs(receipt: Results.Success<ReviewReceipt?>(Receipt(authorsVerified: false))));

        Assert.False(decision.Ready);
        Assert.Equal(["REVIEW-AUTHORS-UNVERIFIED"], Codes(decision));
    }

    [Fact, Trait("Lane", "unit")]
    public void Conflicts_unknown_mergeability_and_an_unreadable_diff_hold()
    {
        Assert.Contains("PR-CONFLICTS", Codes(ReviewReadiness.Decide(Inputs(Pull(mergeable: false)))), StringComparer.Ordinal);
        Assert.Contains("PR-MERGEABILITY-UNKNOWN", Codes(ReviewReadiness.Decide(Inputs(Pull(mergeable: null)))), StringComparer.Ordinal);
        Assert.Contains("DIFF-UNREADABLE", Codes(ReviewReadiness.Decide(Inputs(diff: null))), StringComparer.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public void Holds_are_sorted_and_the_same_inputs_give_the_same_decision()
    {
        var inputs = Inputs(Pull(unresolved: [1], mergeable: false), receipt: Results.Success<ReviewReceipt?>(value: null));

        var first = ReviewReadiness.Decide(inputs);
        var second = ReviewReadiness.Decide(inputs);

        Assert.Equal(Codes(first).Order(StringComparer.Ordinal), Codes(first), StringComparer.Ordinal);
        Assert.Equal(first.InputDigest, second.InputDigest, StringComparer.Ordinal);
        Assert.Equal(Codes(first), Codes(second));
    }

    // TP-10
    [Fact, Trait("Lane", "unit")]
    public void SameHeadChangedInputs_a_dismissal_a_deleted_artifact_or_a_new_policy_change_the_decision()
    {
        var ready = ReviewReadiness.Decide(Inputs());
        var dismissed = ReviewReadiness.Decide(Inputs(Pull([Review(1, Clean, state: "DISMISSED")], digest: "obs-2")));
        var artifact = ReviewReadiness.Decide(Inputs(proof: Proof(artifact: "art-2")));
        var revised = ReviewReadiness.Decide(Inputs(policy: _policy with { Revision = 2 }));

        Assert.True(ready.Ready);
        Assert.False(dismissed.Ready);
        Assert.Equal(4, new[] { ready, dismissed, artifact, revised }.Select(d => d.InputDigest).Distinct(StringComparer.Ordinal).Count());
        Assert.Equal(2, revised.PolicyRevision);
    }
}
