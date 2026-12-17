using Aw.Sindri.Core.Reviews.Readiness;
using Aw.Sindri.Core.Reviews.Recheck;

namespace Aw.Sindri.Tests.Reviews.Recheck;

/// <summary>
/// The decision digest (issue 5222, PR 14, TP-40's key): the canonical target, sorted reasons, proof references and verdict.
/// Poll times and reading digests never change it, so a restarted worker that re-reads an unchanged pull request emits nothing.
/// </summary>
public sealed class RecheckDigestTests
{
    private static readonly DateTimeOffset _at = new(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);
    private static readonly ReadinessHold _threads = new("THREADS-UNRESOLVED", "author", "resolve the threads", "2 open");
    private static readonly ReadinessHold _bot = new("BOT-VERDICT-MISSING", "forge", "wait for the bot", "no review on this head");

    private static ReadinessDecision Decision(IReadOnlyList<ReadinessHold>? holds = null, string head = "aaaa", DateTimeOffset? at = null, string input = "in-1", string observation = "obs-1")
    {
        var h = holds ?? [_bot, _threads];
        return new(input, 4242, 7, "bbbb", "cccc", head, "dddd", 1, h.Count == 0, h, observation, BotVerdict: null, at ?? _at);
    }

    private static ProjectProof Proof(params string[] artifacts) => OwnedProof("author", pull: null, artifacts);

    private static ProjectProof OwnedProof(string owner, string? pull, params string[] artifacts) =>
        new("scope-1", "scope-1", [new RequirementProof("REQ-1", RequirementState.Verified, owner, pull, artifacts, ReasonCode: null, Reason: null)]);

    // TP-40
    [Fact, Trait("Lane", "unit")]
    public void Poll_time_and_reading_digests_never_change_the_digest()
    {
        var first = RecheckDigest.Of(Decision(), Proof("art-1"));
        var reread = RecheckDigest.Of(Decision(at: _at.AddMinutes(5), input: "in-2", observation: "obs-2"), Proof("art-1"));

        Assert.Equal(first, reread);
        Assert.Matches("^[0-9a-f]{64}$", first);
    }

    [Fact, Trait("Lane", "unit")]
    public void Reason_and_artifact_order_never_change_the_digest()
    {
        var first = RecheckDigest.Of(Decision([_bot, _threads]), Proof("art-1", "art-2"));
        var shuffled = RecheckDigest.Of(Decision([_threads, _bot]), Proof("art-2", "art-1"));

        Assert.Equal(first, shuffled);
    }

    [Fact, Trait("Lane", "unit")]
    public void A_changed_target_reason_verdict_or_proof_changes_the_digest()
    {
        var first = RecheckDigest.Of(Decision(), Proof("art-1"));

        Assert.NotEqual(first, RecheckDigest.Of(Decision(head: "eeee"), Proof("art-1")), StringComparer.Ordinal);
        Assert.NotEqual(first, RecheckDigest.Of(Decision([_bot]), Proof("art-1")), StringComparer.Ordinal);
        Assert.NotEqual(first, RecheckDigest.Of(Decision([]), Proof("art-1")), StringComparer.Ordinal);
        Assert.NotEqual(first, RecheckDigest.Of(Decision(), Proof("art-9")), StringComparer.Ordinal);
        Assert.NotEqual(first, RecheckDigest.Of(Decision(), proof: null), StringComparer.Ordinal);
    }

    // Review of #5390: a requirement moving to another owner or sibling pull request is a changed decision
    [Fact, Trait("Lane", "unit")]
    public void A_requirement_owner_or_pull_change_changes_the_digest()
    {
        var first = RecheckDigest.Of(Decision(), OwnedProof("author", pull: null, "art-1"));

        Assert.NotEqual(first, RecheckDigest.Of(Decision(), OwnedProof("reviewer", pull: null, "art-1")), StringComparer.Ordinal);
        Assert.NotEqual(first, RecheckDigest.Of(Decision(), Proof("author", "https://github.com/acme/widgets/pull/9", "art-1")), StringComparer.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public void Holds_with_one_code_and_owner_digest_the_same_in_any_order()
    {
        var wait = new ReadinessHold("CHECKS-PENDING", "forge", "wait for build", "x");
        var rerun = new ReadinessHold("CHECKS-PENDING", "forge", "rerun lint", "y");

        Assert.Equal(RecheckDigest.Of(Decision([wait, rerun]), Proof("art-1")), RecheckDigest.Of(Decision([rerun, wait]), Proof("art-1")));
    }

    [Fact, Trait("Lane", "unit")]
    public void A_separator_inside_a_field_cannot_collide_with_two_fields()
    {
        var joined = new ReadinessHold("CHECKS-PENDING", "forge", "a|b", "x");
        var split = new ReadinessHold("CHECKS-PENDING", "forge|a", "b", "x");
        var newline = new ReadinessHold("CHECKS-PENDING", "forge", "a\nhold|B|c|d", "x");

        var first = RecheckDigest.Of(Decision([joined]), Proof("art-1"));

        Assert.NotEqual(first, RecheckDigest.Of(Decision([split]), Proof("art-1")), StringComparer.Ordinal);
        Assert.NotEqual(RecheckDigest.Of(Decision([newline]), Proof("art-1")), RecheckDigest.Of(Decision([new("CHECKS-PENDING", "forge", "a", "x"), new("B", "c", "d", "x")]), Proof("art-1")), StringComparer.Ordinal);
    }
}
