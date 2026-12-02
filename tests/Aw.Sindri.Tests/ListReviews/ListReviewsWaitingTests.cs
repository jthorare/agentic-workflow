using System.Globalization;
using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Reviews;
using Aw.Sindri.Core.Views;
using Aw.Sindri.Features.ListReviews;

namespace Aw.Sindri.Tests.ListReviews;

/// <summary>The port the 'home-reviews' collector reads: the Waiting on you rows, or null when the Reviews list has no login or no usable connection.</summary>
[Lane(TestLane.Unit)]
public sealed class ListReviewsWaitingTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Waiting_group_rows_come_through_and_yours_stays_out()
    {
        var waiting = Row(3120);
        var yours = Row(3121);
        var port = new ListReviewsWaiting(new FakeList(Response("jthorare", connect: null, [Group(ReviewGroupKind.Waiting, waiting), Group(ReviewGroupKind.Yours, yours)])));

        var rows = await port.Read(Token);

        Assert.Equal([waiting], rows);
    }

    [Fact]
    public async Task No_login_or_a_connect_state_is_unavailable()
    {
        var noLogin = new ListReviewsWaiting(new FakeList(Response(login: null, connect: null, [Group(ReviewGroupKind.Waiting, Row(1))])));
        var connect = new ListReviewsWaiting(new FakeList(Response("jthorare", new ReviewConnect("SND-REVIEW-008", "connect", "Connect GitHub", Connection: null), [])));

        Assert.Null(await noLogin.Read(Token));
        Assert.Null(await connect.Read(Token));
    }

    private static ReviewRow Row(int number) =>
        new("jthorare/agentic-workflow", number, "fix: the home rank", "ana", Draft: false, KnownInstants.Epoch, KnownInstants.Epoch,
            ReviewWaitingKind.Requested, "review requested", NewCommits: null, ReviewCi.Pass, RequiredOpen: null, ReviewRequiredState.NotRead, RequiredText: null, ClaimsDoc: false, string.Create(CultureInfo.InvariantCulture, $"/reviews/jthorare/agentic-workflow/{number}"));

    private static ReviewListGroup Group(ReviewGroupKind kind, ReviewRow row) =>
        new(kind, kind.ToString(), [new ReviewSection(ReviewSectionBy.Repo, Key: null, "jthorare/agentic-workflow", [row])]);

    private static ListReviewsResponse Response(string? login, ReviewConnect? connect, IReadOnlyList<ReviewListGroup> groups) =>
        new(new AsOf(Cursor: 0, LedgerHead: 0, ProjectedAt: null, Rebuilding: false, Stalled: false), login, LoginPrompt: null, Notice: null, Freshness: [], Stale: null,
            new ReviewLibrary("ok", Docs: 0, WithErrors: 0, UnreadableRoots: 0, Text: string.Empty), groups.Count, groups, Empty: null, connect);

    private sealed class FakeList(ListReviewsResponse response) : IService<ListReviewsRequest, ListReviewsResponse>
    {
        public ValueTask<Result<ListReviewsResponse>> Handle(ListReviewsRequest request, CancellationToken cancellationToken) =>
            ValueTask.FromResult(Results.Success(response));
    }
}
