using System.Net;
using System.Text.Json.Nodes;
using Aw.Kernel;
using Aw.Kernel.Json;
using Aw.Kernel.Testing;
using Aw.Sindri.Contracts.Boards;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.Tests.ReviewPage;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Board;

namespace Aw.Sindri.Ui.Tests.Board;

/// <summary>What "Review" on a card says of the newest review, and which pull request it opens (issue 7055).</summary>
[Lane(TestLane.Unit)]
public sealed class BoardCardReviewTests : IDisposable
{
    private static readonly Uri _url = new("http://127.0.0.1:7410/");

    private static readonly BoardCardView _served = BoardSamples.Card("crd_1", "In Review", "Fix the login", BoardSamples.Pr(2071) with { Pr = "acme/api#2071" });

    private readonly FakeSindriApi _server = new();
    private readonly BoardHubViewModel _hub;
    private readonly List<(string Card, string Repo, int Number)> _asked = [];

    public BoardCardReviewTests()
    {
        _hub = new BoardHubViewModel(_server, new Preferences(new InMemoryPreferencesStore()));
        _hub.ReviewRequested += (_, e) => _asked.Add((e.Card.Id, e.Repo, e.Number));
        _hub.SetShown(shown: true);
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose() => _hub.Dispose();

    [Fact]
    public async Task A_card_that_nobody_reviewed_says_Review()
    {
        var card = await Card(_served);

        Assert.Equal((true, "Review", "Review #2071"), (card.ShowsReview, card.ReviewText, card.ReviewName));
    }

    [Theory]
    [InlineData("running", "Review · running")]
    [InlineData("waiting", "Review · running")]
    [InlineData("failed", "Review · failed")]
    [InlineData("cancelled", "Review")]
    public async Task A_review_without_a_result_says_how_it_stands(string status, string text)
    {
        ReviewFindingsRun.Serve(_server, status);

        Assert.Equal(text, (await Card(_served)).ReviewText);
    }

    [Fact]
    public async Task An_ended_review_says_how_many_findings_it_has()
    {
        Findings(2);

        var card = await Card(_served);

        Assert.Equal(("Review · 2 findings", "Review #2071, 2 findings"), (card.ReviewText, card.ReviewName));
    }

    [Fact]
    public async Task A_review_without_findings_says_so()
    {
        Findings(0);

        Assert.Equal("Review · no findings", (await Card(_served)).ReviewText);
    }

    [Fact]
    public async Task Findings_of_an_older_commit_are_not_told_as_the_newest()
    {
        Findings(1);
        _hub.HeadOf = static pull => string.Equals(pull, "acme/api#2071", StringComparison.Ordinal) ? "ffffffffffffffffffffffffffffffffffffffff" : null;

        Assert.Equal("Review · 1 finding, older commit", (await Card(_served)).ReviewText);
    }

    [Fact]
    public async Task A_review_of_another_pull_request_is_not_this_cards()
    {
        Findings(2);

        Assert.Equal("Review", (await Card(BoardSamples.Card("crd_1", "In Review", "Fix the login", BoardSamples.Pr(42)))).ReviewText);
    }

    [Fact]
    public async Task An_ended_run_is_read_once_and_a_running_one_again_when_it_ended()
    {
        ReviewFindingsRun.Serve(_server, "running");
        var card = await Card(_served);
        await _hub.Refresh(_url, Token);
        var whileRunning = _server.WorkflowRunCalls;

        Findings(1);
        await _hub.Refresh(_url, Token);
        await _hub.Refresh(_url, Token);

        Assert.Equal((1, 2, "Review · 1 finding"), (whileRunning, _server.WorkflowRunCalls, card.ReviewText));
    }

    [Fact]
    public async Task A_review_shows_when_its_workflow_was_deleted_and_made_again()
    {
        Findings(2);
        _server.WorkflowRunsAnswers["pr-review-2"] = _server.WorkflowRunsAnswers["pr-review"];
        _ = _server.WorkflowRunsAnswers.Remove("pr-review");
        var deleted = JsonNode.Parse(GoldenFiles.Api("workflows-slug", "found"))!.AsObject();
        deleted["archivedAt"] = "2026-01-01T00:00:00Z";
        _server.WorkflowAnswers["pr-review"] = new RouteAnswer(HttpStatusCode.OK, deleted.ToJsonString());

        Assert.Equal("Review · 2 findings", (await Card(_served)).ReviewText);
    }

    [Fact]
    public async Task One_pull_request_opens_at_once()
    {
        var card = await Card(_served);

        var pick = await card.Review(Token);

        Assert.Empty(pick);
        Assert.Equal([("crd_1", "acme/api", 2071)], _asked);
    }

    [Fact]
    public async Task Several_pull_requests_are_given_to_pick_from_and_only_the_picked_one_opens()
    {
        _server.CardReplies = new CardReplyDetailView(Links: [new CardLinkView("pr", "acme/api#7"), new CardLinkView("session", "claude-code/ses_1"), new CardLinkView("pr", "ACME/api#2071")]);
        var card = await Card(_served);

        var pick = await card.Review(Token);
        var askedBeforeThePick = _asked.Count;
        card.ReviewPull(pick[1]);

        Assert.Equal(["acme/api#2071", "acme/api#7"], pick, StringComparer.Ordinal);
        Assert.Equal(("acme/api#2071 · Fix the login timeout", "acme/api#7"), (card.ReviewChoice(pick[0]), card.ReviewChoice(pick[1])));
        Assert.Equal(0, askedBeforeThePick);
        Assert.Equal([("crd_1", "acme/api", 7)], _asked);
    }

    [Fact]
    public async Task A_failed_read_of_the_links_opens_the_main_pull_request()
    {
        _server.CardRepliesError = KernelErrors.Unavailable.With("down");
        var card = await Card(_served);

        _ = await card.Review(Token);

        Assert.Equal([("crd_1", "acme/api", 2071)], _asked);
    }

    [Fact]
    public async Task A_linked_pull_request_with_no_known_state_can_be_reviewed_and_a_merged_one_not()
    {
        var linked = _served with { Pr = null };
        var unknown = (await Card(linked)).ShowsReview;
        var merged = (await Card(linked with { PrMerged = true })).ShowsReview;

        Assert.Equal((true, false), (unknown, merged));
    }

    [Fact]
    public async Task No_page_opens_once_the_board_is_left()
    {
        var card = await Card(_served);
        _hub.SetShown(shown: false);

        _ = await card.Review(Token);

        Assert.Empty(_asked);
    }

    [Fact]
    public void The_cards_answer_names_its_links()
    {
        var read = AwJson.Deserialize<CardReplyDetailView>("""{"card":{"version":4},"links":[{"kind":"pr","reference":"acme/api#7","at":"2026-01-02T03:04:05+00:00","from":null,"primary":false}]}"""u8.ToArray(), SindriApiClient.Json);

        Assert.Equal([new CardLinkView("pr", "acme/api#7")], read.Value.Links);
    }

    private void Findings(int count) => ReviewFindingsRun.Serve(_server, "succeeded", findings: [.. Enumerable.Range(1, count).Select(static line => ReviewFindingsRun.Finding("src/a.cs", line, "issue", "Wrong"))]);

    private async Task<BoardCardViewModel> Card(BoardCardView served)
    {
        _server.SeedBoards(BoardSamples.Board([served], [], leftBehind: 0, BoardSamples.Github));
        await _hub.Refresh(_url, Token);
        return _hub.Columns.SelectMany(static c => c.All).Single();
    }
}
