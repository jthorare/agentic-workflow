using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Forge;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Reviews.Readiness;
using Aw.Sindri.Core.Reviews.Recheck;
using Aw.Sindri.Features.GetReviewReadiness;
using Aw.Sindri.Features.Recheck;
using Aw.Sindri.Testing.Forge;
using Aw.Sindri.Testing.Recheck;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.Reviews.Recheck;

/// <summary>
/// The readiness service as the one writer of fenced reads (issue 5222, PR 14, TP-39): a request with a guard records only
/// through the recheck gate; a request without one keeps PR 2's path, untouched.
/// </summary>
public sealed class FencedReadinessTests
{
    private const string Link = "https://github.com/acme/widgets/pull/7";
    private static readonly string _head = new('a', 40);
    private static readonly string _base = new('b', 40);
    private static readonly string _mergeBase = new('c', 40);
    private static readonly RecheckKey _key = RecheckKey.Pull(4242, 7);

    private static ObservedPull Observation() =>
        new(
            new ObservedPullTarget(4242, Link, 7, "main", _base, _mergeBase, _head, Open: true, Draft: true, Mergeable: true),
            Complete: true,
            [],
            [],
            [],
            [],
            [new ObservedPullCheck("build", IsStatus: false, 15368, "success")],
            new ObservedPullPolicy(Known: true, [new ObservedPullRequirement("build", 15368)]),
            "obs-1");

    private static async Task<(GetReviewReadinessService Service, FakeReadinessDecisions Decisions, FakeRecheckSlots Slots, TargetSnapshot Before)> Build(bool withGate = true)
    {
        var pulls = new FakePullRequests(["github.com"]);
        _ = pulls.Add(new PullRepo("github.com", "acme", "widgets"), 7, "feature", _head);
        pulls.Observations[Link] = Observation();
        var diff = PullDiff.Digest((await pulls.Files(Link, CancellationToken.None)).Value);
        var offered = RecheckFencing.Offer(RecheckSlot.Empty(_key), new RecheckDelivery(_key, RecheckDeliveryId.From("dlv-1"), RecheckSource.Manual, CardVersion: null));
        var slots = new FakeRecheckSlots();
        slots.Seed(RecheckFencing.Begin(offered.Slot, offered.Next!).Slot);
        var decisions = new FakeReadinessDecisions();
        var service = new GetReviewReadinessService(
            pulls,
            new Policy(),
            new NoReceipts(),
            new ScopeProof(),
            decisions,
            new FakeTimeProvider(new DateTimeOffset(2026, 12, 1, 12, 0, 0, TimeSpan.Zero)),
            withGate ? new RecheckGate(slots, new FakeRecheckCards()) : null);
        return (service, decisions, slots, new TargetSnapshot(_base, _mergeBase, _head, diff, "scope-1", 1));
    }

    private static RecheckGuard Guard(TargetSnapshot before) => new(new RecheckFence(_key, 1), before, Card: null);

    // TP-39
    [Fact, Trait("Lane", "unit")]
    public async Task A_fenced_read_records_once_through_the_gate()
    {
        var (service, decisions, slots, before) = await Build();

        var result = await service.Handle(new GetReviewReadinessRequest(Link, Guard(before)), TestContext.Current.CancellationToken);

        Assert.True(result.Value.Recorded);
        _ = Assert.Single(decisions.Records);
        Assert.Equal(RecheckPhase.Idle, (await slots.Read(_key, CancellationToken.None)).Value.Phase);
    }

    // TP-38 through the service
    [Fact, Trait("Lane", "unit")]
    public async Task A_fenced_read_whose_head_moved_records_nothing()
    {
        var (service, decisions, _, before) = await Build();

        var result = await service.Handle(new GetReviewReadinessRequest(Link, Guard(before with { Head = new string('e', 40) })), TestContext.Current.CancellationToken);

        Assert.Equal(SindriErrors.RecheckTargetMoved.Code, result.Error.Code);
        Assert.Empty(decisions.Records);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_fenced_read_with_no_gate_registered_is_refused_and_records_nothing()
    {
        var (service, decisions, _, before) = await Build(withGate: false);

        var result = await service.Handle(new GetReviewReadinessRequest(Link, Guard(before)), TestContext.Current.CancellationToken);

        Assert.Equal(SindriErrors.RecheckUnavailable.Code, result.Error.Code);
        Assert.Empty(decisions.Records);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_read_without_a_guard_never_asks_the_gate()
    {
        var (service, decisions, slots, _) = await Build();
        slots.Seed(RecheckSlot.Empty(_key));

        var result = await service.Handle(new GetReviewReadinessRequest(Link), TestContext.Current.CancellationToken);

        Assert.True(result.Value.Recorded);
        _ = Assert.Single(decisions.Records);
    }

    // Review of #5390: an unchanged re-read is "already recorded", not a failed record
    [Fact, Trait("Lane", "unit")]
    public async Task An_unchanged_fenced_reread_keeps_the_decision_and_adds_no_unrecorded_hold()
    {
        var (service, decisions, slots, before) = await Build();
        var first = await service.Handle(new GetReviewReadinessRequest(Link, Guard(before)), TestContext.Current.CancellationToken);
        var idle = (await slots.Read(_key, CancellationToken.None)).Value;
        var offered = RecheckFencing.Offer(idle, new RecheckDelivery(_key, RecheckDeliveryId.From("dlv-2"), RecheckSource.Schedule, CardVersion: null));
        slots.Seed(RecheckFencing.Begin(offered.Slot, offered.Next!).Slot);

        var second = await service.Handle(new GetReviewReadinessRequest(Link, new RecheckGuard(offered.Next!, before, Card: null)), TestContext.Current.CancellationToken);

        Assert.False(second.Value.Recorded);
        Assert.Equal(first.Value.Decision.Ready, second.Value.Decision.Ready);
        Assert.Equal(first.Value.Decision.Holds, second.Value.Decision.Holds);
        Assert.DoesNotContain(second.Value.Decision.Holds, h => h.Code == "DECISION-UNRECORDED");
        _ = Assert.Single(decisions.Records);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_fenced_append_that_fails_holds_with_the_record_errors_code()
    {
        var (service, decisions, _, before) = await Build();
        decisions.Broken = true;

        var result = await service.Handle(new GetReviewReadinessRequest(Link, Guard(before)), TestContext.Current.CancellationToken);

        Assert.False(result.Value.Recorded);
        var hold = Assert.Single(result.Value.Decision.Holds, h => h.Code == "DECISION-UNRECORDED");
        Assert.Contains(SindriErrors.ReadyRecordFailed.Code, hold.Detail, StringComparison.Ordinal);
    }

    private sealed class Policy : IReadinessPolicySource
    {
        public ValueTask<Result<ReadinessPolicy>> Read(CancellationToken cancellationToken) => ValueTask.FromResult(Results.Success(new ReadinessPolicy(1, [900], ["^clean$"])));
    }

    private sealed class NoReceipts : IReviewReceipts
    {
        public ValueTask<Result<ReviewReceipt?>> Newest(long repoId, int number, CancellationToken cancellationToken) => ValueTask.FromResult(Results.Success<ReviewReceipt?>(value: null));

        public ValueTask<Result<bool>> Append(ReviewReceipt receipt, CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    private sealed class ScopeProof : IProjectProofReader
    {
        public ValueTask<Result<ProjectProof>> Read(ProjectProofRequest request, CancellationToken cancellationToken) =>
            ValueTask.FromResult(Results.Success(new ProjectProof("scope-1", "scope-1", [])));
    }
}
