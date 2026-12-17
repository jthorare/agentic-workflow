using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Forge;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Reviews.Readiness;
using Aw.Sindri.Features.RecordReviewReceipt;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Forge;
using Aw.Sindri.Testing.Launch;

namespace Aw.Sindri.Tests.Reviews.Receipts;

/// <summary>
/// The review receipt write (issue 5222, position 03): only a session Sindri launched may write one, under the session id the host reported
/// for that launch; Sindri reads every key from the forge itself, trusts none from the caller, and marks the authors unverified.
/// </summary>
public sealed class RecordReviewReceiptTests
{
    private const string Link = "https://github.com/acme/widgets/pull/7";
    private const string Launch = "LCH-00000000000000000000000000000001";
    private const string Proof = "launch-proof-1";
    private static readonly string _head = new('a', 40);
    private static readonly SessionId _reported = SessionId.From("0b1c2d3e-0000-4000-8000-000000000001");

    private static ObservedPull Observation(string? mergeBase = "use-default") =>
        new(
            new ObservedPullTarget(4242, Link, 7, "main", new string('b', 40), mergeBase == "use-default" ? new string('c', 40) : mergeBase, _head, Open: true, Draft: true, Mergeable: true),
            Complete: true, [], [], [], [], [], new ObservedPullPolicy(Known: true, []), "obs-1");

    private static LaunchRow Row(SessionId? reported) =>
        new(LaunchId.From(Launch), ItemId.From("ITM-00000000000000000000000000000001"), RepoName.From("widgets"), LaunchMode.Open, AgentId.From("claude-code"), "click", LaunchState.Started,
            DateTimeOffset.UnixEpoch, OutcomeAt: null, Code: null, Message: null, Stage: null, SessionId: null, reported, TabTitle: null, Viewer: null, Late: false,
            Attach: null, CatalogSource: null, ArgvHash: null, Ended: null, LaunchStep.None, Sequence: 1);

    private static (RecordReviewReceiptService Service, Receipts Receipts, FakePullRequests Pulls) Build(CallerContext? caller, LaunchRow? row = null, ObservedPull? observation = null)
    {
        var pulls = new FakePullRequests(["github.com"]);
        _ = pulls.Add(new PullRepo("github.com", "acme", "widgets"), 7, "feature", _head);
        pulls.Observations[Link] = observation ?? Observation();
        var receipts = new Receipts();
        var files = new FakeLaunchFiles();
        files.Open(LaunchId.From(Launch), Proof);
        return (new RecordReviewReceiptService(new FixedCallerContextAccessor(caller), new Launches(row), files, pulls, receipts), receipts, pulls);
    }

    private static Task<Result<RecordReviewReceiptResponse>> Write(RecordReviewReceiptService service, IReadOnlyList<ReceiptFinding>? findings = null, string? secret = Proof) =>
        service.Handle(new RecordReviewReceiptRequest(Link, findings, secret is null ? null : new LaunchSecret(secret)), TestContext.Current.CancellationToken).AsTask();

    [Fact, Trait("Lane", "unit")]
    public async Task RecordReviewReceipt_refuses_a_caller_that_sindri_did_not_launch()
    {
        var human = Build(new CallerContextBuilder().Human().Build());
        var session = Build(new CallerContextBuilder().Session().Build());

        var a = await Write(human.Service);
        var b = await Write(session.Service);

        Assert.Equal(SindriErrors.ReadyReceiptRefused.Code, a.Error.Code);
        Assert.Equal(SindriErrors.ReadyReceiptRefused.Code, b.Error.Code);
        Assert.Empty(human.Receipts.Appended);
        Assert.Empty(session.Receipts.Appended);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_launch_with_no_reported_session_is_refused()
    {
        var (service, receipts, _) = Build(new CallerContextBuilder().Launched(Launch).Build(), Row(reported: null));

        var result = await Write(service);

        Assert.Equal(SindriErrors.ReadyReceiptRefused.Code, result.Error.Code);
        Assert.Empty(receipts.Appended);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_launched_reviewer_gets_a_receipt_keyed_by_what_the_forge_says_with_authors_unverified()
    {
        var (service, receipts, pulls) = Build(new CallerContextBuilder().Launched(Launch).Build(), Row(_reported));
        var files = await pulls.Files(Link, TestContext.Current.CancellationToken);

        var result = await Write(service);

        var receipt = Assert.Single(receipts.Appended);
        Assert.Equal(receipt, result.Value.Receipt);
        Assert.Equal((4242L, 7, new string('b', 40), new string('c', 40), _head), (receipt.RepoId, receipt.Number, receipt.BaseTip, receipt.MergeBase, receipt.Head));
        Assert.Equal(PullDiff.Digest(files.Value), receipt.DiffDigest);
        Assert.Equal(_reported.Value, receipt.ReviewerSession);
        Assert.False(receipt.AuthorsVerified);
        Assert.Matches("^[0-9a-f]{64}$", receipt.Digest);
        Assert.DoesNotContain(pulls.Calls, c => c is not ("Observe" or "Files"));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task An_unreadable_merge_base_or_diff_writes_no_receipt()
    {
        var caller = new CallerContextBuilder().Launched(Launch).Build();
        var noBase = Build(caller, Row(_reported), Observation(mergeBase: null));
        var noDiff = Build(caller, Row(_reported));
        noDiff.Pulls.FilesFailure = SindriErrors.ForgeUnavailable.With("down");

        var a = await Write(noBase.Service);
        var b = await Write(noDiff.Service);

        Assert.Equal(SindriErrors.ReadyReceiptKeysUnreadable.Code, a.Error.Code);
        Assert.Equal(SindriErrors.ReadyReceiptKeysUnreadable.Code, b.Error.Code);
        Assert.Empty(noBase.Receipts.Appended);
        Assert.Empty(noDiff.Receipts.Appended);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task The_same_review_twice_has_the_same_digest()
    {
        var (service, receipts, _) = Build(new CallerContextBuilder().Launched(Launch).Build(), Row(_reported));

        var first = await Write(service);
        var second = await Write(service);

        Assert.Equal(first.Value.Receipt.Digest, second.Value.Receipt.Digest);
        Assert.False(second.Value.Recorded);
        _ = Assert.Single(receipts.Appended);
    }

    // review of #5463: knowing an open launch id is not enough; the caller proves the launch with its secret, like heartbeat and exit
    [Theory, Trait("Lane", "unit")]
    [InlineData(null)]
    [InlineData("wrong-proof")]
    public async Task A_missing_or_wrong_launch_secret_is_refused_and_writes_nothing(string? secret)
    {
        var (service, receipts, _) = Build(new CallerContextBuilder().Launched(Launch).Build(), Row(_reported));

        var result = await Write(service, secret: secret);

        Assert.Equal(SindriErrors.AuthLaunchSecret.Code, result.Error.Code);
        Assert.Empty(receipts.Appended);
    }

    // position 03b: learning (09) groups by the reviewer's target and title and lists providers; none of it may come from the author later
    [Fact, Trait("Lane", "unit")]
    public async Task A_receipt_carries_the_reviewers_findings_and_its_launchs_provider()
    {
        ReceiptFinding[] findings = [new(ReviewFindingId.From("src-a-cs-missing-timeout"), "lin-1", "skills/review/lenses/proof-and-performance.md", "missing timeout on retry")];
        var (service, receipts, _) = Build(new CallerContextBuilder().Launched(Launch).Build(), Row(_reported));
        var (bare, _, _) = Build(new CallerContextBuilder().Launched(Launch).Build(), Row(_reported));

        var result = await Write(service, findings);
        var without = await Write(bare);

        var receipt = Assert.Single(receipts.Appended);
        Assert.Equal("claude-code", receipt.Provider);
        Assert.Equal(findings, receipt.Findings);
        Assert.NotEqual(without.Value.Receipt.Digest, result.Value.Receipt.Digest, StringComparer.Ordinal);
    }

    private sealed class Launches(LaunchRow? row) : ILaunchViews
    {
        public ValueTask<Result<LaunchRow?>> Get(LaunchId launch, CancellationToken cancellationToken) => ValueTask.FromResult(Results.Success(row is not null && row.Id == launch ? row : null));

        public ValueTask<Result<IReadOnlyList<LaunchRow>>> ForItem(ItemId item, CancellationToken cancellationToken) => throw new NotSupportedException();

        public ValueTask<Result<IReadOnlyList<LaunchRow>>> ForRepo(RepoName repo, CancellationToken cancellationToken) => throw new NotSupportedException();

        public ValueTask<Result<IReadOnlyList<LaunchRow>>> Since(DateTimeOffset since, CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    private sealed class Receipts : IReviewReceipts
    {
        internal List<ReviewReceipt> Appended { get; } = [];

        public ValueTask<Result<ReviewReceipt?>> Newest(long repoId, int number, CancellationToken cancellationToken) => ValueTask.FromResult(Results.Success<ReviewReceipt?>(Appended.LastOrDefault()));

        public ValueTask<Result<bool>> Append(ReviewReceipt receipt, CancellationToken cancellationToken)
        {
            if (Appended.Exists(r => r.Digest == receipt.Digest))
            {
                return ValueTask.FromResult(Results.Success(value: false));
            }

            Appended.Add(receipt);
            return ValueTask.FromResult(Results.Success(value: true));
        }
    }
}
