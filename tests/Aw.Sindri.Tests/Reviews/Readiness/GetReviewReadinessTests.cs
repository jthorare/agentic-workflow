using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Forge;
using Aw.Sindri.Core.Reviews.Readiness;
using Aw.Sindri.Features.GetReviewReadiness;
using Aw.Sindri.Testing.Forge;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.Reviews.Readiness;

/// <summary>
/// The readiness service (issue 5222, PR 2): one strict forge reading, the diff, the policy, the receipt and the proof, decided
/// once and recorded once per distinct input. Read-only toward the forge.
/// </summary>
public sealed class GetReviewReadinessTests
{
    private const string Link = "https://github.com/acme/widgets/pull/7";
    private const string Clean = "Bugbot reviewed your changes and found no bugs!";
    private static readonly string _head = new('a', 40);
    private static readonly string _base = new('b', 40);
    private static readonly string _mergeBase = new('c', 40);

    private static ObservedPull Observation(string digest = "obs-1") =>
        new(
            new ObservedPullTarget(4242, Link, 7, "main", _base, _mergeBase, _head, Open: true, Draft: true, Mergeable: true),
            Complete: true,
            [],
            [],
            [new ObservedPullReview(1, "COMMENTED", _head, new ObservedPullActor(900, "checker[bot]", IsBot: true, AppId: null), new DateTimeOffset(2026, 12, 1, 9, 0, 0, TimeSpan.Zero), Clean, "body-1", Url: null)],
            [],
            [new ObservedPullCheck("build", IsStatus: false, 15368, "success")],
            new ObservedPullPolicy(Known: true, [new ObservedPullRequirement("build", 15368)]),
            digest);

    private static (GetReviewReadinessService Service, FakePullRequests Pulls, Decisions Decisions, Receipts Receipts) Build(ObservedPull? observation = null, bool proofAvailable = true)
    {
        var pulls = new FakePullRequests(["github.com"]);
        _ = pulls.Add(new PullRepo("github.com", "acme", "widgets"), 7, "feature", _head);
        pulls.Observations[Link] = observation ?? Observation();
        var decisions = new Decisions();
        var receipts = new Receipts();
        var service = new GetReviewReadinessService(
            pulls,
            new Policy(new ReadinessPolicy(1, [900], ["^Bugbot reviewed your changes and found no bugs!$"])),
            receipts,
            new Proof(proofAvailable),
            decisions,
            new FakeTimeProvider(new DateTimeOffset(2026, 12, 1, 12, 0, 0, TimeSpan.Zero)));
        return (service, pulls, decisions, receipts);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Every_input_present_and_clean_is_ready_and_recorded_once()
    {
        var (service, pulls, decisions, receipts) = Build();
        receipts.Diff = await DiffOf(pulls);

        var first = await service.Handle(new GetReviewReadinessRequest(Link), TestContext.Current.CancellationToken);
        var second = await service.Handle(new GetReviewReadinessRequest(Link), TestContext.Current.CancellationToken);

        Assert.True(first.IsSuccess, first.IsError ? first.Error.Message : null);
        Assert.True(first.Value.Decision.Ready, string.Join(", ", first.Value.Decision.Holds.Select(h => h.Code)));
        Assert.True(first.Value.Recorded);
        Assert.False(second.Value.Recorded);
        _ = Assert.Single(decisions.Records);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Missing_producers_hold_and_the_hold_is_recorded()
    {
        var (service, _, decisions, receipts) = Build(proofAvailable: false);
        receipts.Unavailable = true;

        var result = await service.Handle(new GetReviewReadinessRequest(Link), TestContext.Current.CancellationToken);

        Assert.False(result.Value.Decision.Ready);
        Assert.Contains("PROOF-READER-UNAVAILABLE", result.Value.Decision.Holds.Select(h => h.Code), StringComparer.Ordinal);
        Assert.Contains("REVIEW-RECEIPT-UNAVAILABLE", result.Value.Decision.Holds.Select(h => h.Code), StringComparer.Ordinal);
        _ = Assert.Single(decisions.Records);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_forge_that_reads_nothing_is_an_error_not_a_decision()
    {
        var (service, pulls, decisions, _) = Build();
        pulls.Observations.Clear();

        var result = await service.Handle(new GetReviewReadinessRequest(Link), TestContext.Current.CancellationToken);

        Assert.True(result.IsError);
        Assert.Empty(decisions.Records);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_truncated_diff_holds()
    {
        var (service, pulls, _, receipts) = Build();
        receipts.Diff = await DiffOf(pulls);
        pulls.FilesFailure = SindriErrors.ForgeUnavailable.With("down");

        var result = await service.Handle(new GetReviewReadinessRequest(Link), TestContext.Current.CancellationToken);

        Assert.Contains("DIFF-UNREADABLE", result.Value.Decision.Holds.Select(h => h.Code), StringComparer.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_decision_that_cant_be_recorded_is_returned_as_a_hold()
    {
        var (service, pulls, decisions, receipts) = Build();
        receipts.Diff = await DiffOf(pulls);
        decisions.Broken = true;

        var result = await service.Handle(new GetReviewReadinessRequest(Link), TestContext.Current.CancellationToken);

        Assert.False(result.Value.Decision.Ready);
        Assert.Contains("DECISION-UNRECORDED", result.Value.Decision.Holds.Select(h => h.Code), StringComparer.Ordinal);
        Assert.False(result.Value.Recorded);
    }

    // review of #5406: a null merge base or diff never reaches the proof reader as an empty string
    [Fact, Trait("Lane", "unit")]
    public async Task An_unreadable_merge_base_or_diff_skips_the_proof_reader()
    {
        var noBase = Observation() with { Target = Observation().Target with { MergeBase = null } };
        var (first, firstProof) = WithProof(Build(noBase).Pulls);
        var truncatedPulls = Build().Pulls;
        truncatedPulls.FilesFailure = SindriErrors.ForgeUnavailable.With("down");
        var (second, secondProof) = WithProof(truncatedPulls);

        var a = await first.Handle(new GetReviewReadinessRequest(Link), TestContext.Current.CancellationToken);
        var b = await second.Handle(new GetReviewReadinessRequest(Link), TestContext.Current.CancellationToken);

        Assert.Contains("PROOF-NOT-READ", a.Value.Decision.Holds.Select(h => h.Code), StringComparer.Ordinal);
        Assert.Contains("PROOF-NOT-READ", b.Value.Decision.Holds.Select(h => h.Code), StringComparer.Ordinal);
        Assert.Equal(0, firstProof.Reads + secondProof.Reads);
    }

    private static (GetReviewReadinessService Service, Proof Proof) WithProof(FakePullRequests pulls)
    {
        var proof = new Proof(available: true);
        var service = new GetReviewReadinessService(pulls, new Policy(new ReadinessPolicy(1, [900], ["^x$"])), new Receipts(), proof, new Decisions(), new FakeTimeProvider(new DateTimeOffset(2026, 12, 1, 12, 0, 0, TimeSpan.Zero)));
        return (service, proof);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task The_service_never_writes_to_the_forge()
    {
        var (service, pulls, _, _) = Build();

        _ = await service.Handle(new GetReviewReadinessRequest(Link), TestContext.Current.CancellationToken);

        Assert.Equal(["Files", "Observe"], pulls.Calls.Order(StringComparer.Ordinal), StringComparer.Ordinal);
    }

    // The diff digest the service computes, through the same port; the receipt must name it to be current.
    private static async Task<string> DiffOf(FakePullRequests pulls)
    {
        var files = await pulls.Files(Link, TestContext.Current.CancellationToken);
        return PullDiff.Digest(files.Value) ?? string.Empty;
    }

    private sealed class Policy(ReadinessPolicy policy) : IReadinessPolicySource
    {
        public ValueTask<Result<ReadinessPolicy>> Read(CancellationToken cancellationToken) => ValueTask.FromResult(Results.Success(policy));
    }

    private sealed class Receipts : IReviewReceipts
    {
        internal bool Unavailable { get; set; }

        internal string Diff { get; set; } = string.Empty;

        public ValueTask<Result<ReviewReceipt?>> Newest(long repoId, int number, CancellationToken cancellationToken) =>
            ValueTask.FromResult(Unavailable
                ? Results.Failure<ReviewReceipt?>(SindriErrors.ReadyReceiptsUnavailable.With("none"))
                : Results.Success<ReviewReceipt?>(new ReviewReceipt(4242, 7, _base, _mergeBase, _head, Diff, "reviewer", "receipt-1", AuthorsVerified: true)));
        public ValueTask<Result<bool>> Append(ReviewReceipt receipt, CancellationToken cancellationToken) => ValueTask.FromResult(Results.Success(value: true));
    }

    private sealed class Proof(bool available) : IProjectProofReader
    {
        internal int Reads { get; private set; }

        public ValueTask<Result<ProjectProof>> Read(ProjectProofRequest request, CancellationToken cancellationToken) =>
            ValueTask.FromResult(++Reads > 0 && available
                ? Results.Success(new ProjectProof("s", "s", [new RequirementProof("REQ-1", RequirementState.Verified, "author", PullLink: null, ["a"], ReasonCode: null, Reason: null)]))
                : Results.Failure<ProjectProof>(SindriErrors.ReadyProofUnavailable.With("none")));
    }

    private sealed class Decisions : IReadinessDecisions
    {
        internal List<ReadinessDecision> Records { get; } = [];

        internal bool Broken { get; set; }

        public ValueTask<Result<bool>> Append(ReadinessDecision decision, CancellationToken cancellationToken)
        {
            if (Broken)
            {
                return ValueTask.FromResult(Results.Failure<bool>(SindriErrors.ReadyRecordFailed.With("disk full")));
            }

            var added = !Records.Exists(r => string.Equals(r.InputDigest, decision.InputDigest, StringComparison.Ordinal));
            if (added)
            {
                Records.Add(decision);
            }

            return ValueTask.FromResult(Results.Success(added));
        }
    }
}
