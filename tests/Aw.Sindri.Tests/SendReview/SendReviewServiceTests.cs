using Aw.Kernel;
using Aw.Kernel.Ids;
using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Forge;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Reviews;
using Aw.Sindri.Core.Text;
using Aw.Sindri.Features.SendReview;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Forge;

namespace Aw.Sindri.Tests.SendReview;

/// <summary>Sending a review from the page (issue 3099): one press is one review with all its comments, a repeat posts nothing, and a PR that moved on gets nothing.</summary>
[Lane(TestLane.Unit)]
public sealed class SendReviewServiceTests : IDisposable
{
    private const string Press = "6f1f6e0a-9d0b-4a55-9b1a-0d8f4f3b7a11";
    private const string MadeUpToken = "made-up-token-0000";
    private static readonly string _head = new('a', 40);
    private static readonly SendReviewComment[] _three = [new("src/Sync.cs", 41, "one"), new("src/Sync.cs", 42, "two"), new("src/Sync.cs", 43, "three")];
    private readonly SliceHarness _h = new();
    private readonly FakePullRequests _forge = new(["github.com"]) { SelfLogin = "sindri-bot" };
    private readonly FakePull _pull;
    private readonly ReviewSendGate _gate = new();
    private readonly SendReviewService _service;

    public SendReviewServiceTests()
    {
        _pull = _forge.Add(new PullRepo("github.com", "acme", "api"), 1, "feat/retry", _head);
        _pull.Files = [new PullFile("src/Sync.cs", PreviousPath: null, PullFileStatus.Modified, 3, 0, "@@ -40,0 +41,3 @@\n+a\n+b\n+c")];
        var record = new ReviewPull("acme/api", 1, "Add retry budget", "sam-dev", Draft: false, new DateTimeOffset(2025, 12, 29, 12, 0, 0, TimeSpan.Zero), new DateTimeOffset(2025, 12, 31, 12, 0, 0, TimeSpan.Zero), _head, [], [], ReviewersRead: true, [], Url: "https://github.com/acme/api/pull/1");
        var facts = new FakeReviewFacts().With(new ReviewFactsSnapshot([record], Github: null, new ReviewLibraryFacts(Reading: false, Docs: 0, WithErrors: 0, [])));
        _service = new SendReviewService(_h.Callers, new Repos(), facts, _forge, new Mask(), _gate);
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose() => _gate.Dispose();

    private static SendReviewRequest Request(string repo = "api", int number = 1, string? head = null, IReadOnlyList<SendReviewComment>? comments = null) =>
        new("acme", repo, number, "approve", head ?? _head, Press, "Looks right.", comments ?? _three);

    private async Task<Result<SendReviewResponse>> Send(SendReviewRequest request, CallerClass caller = CallerClass.Human)
    {
        using var entered = _h.Callers.Enter(new CallerContext(caller, Terminal: false, "test", _h.Ids.New<CommandId>(), _h.Ids.New<CorrelationId>(), Repo: null));
        return await _service.Handle(request, Token);
    }

    [Fact]
    public async Task An_approval_with_three_comments_is_one_review_on_the_forge()
    {
        var sent = await Send(Request());

        Assert.Equal("sent", sent.Value.Outcome);
        var review = Assert.Single(_pull.Reviews).Value;
        Assert.Equal((PullReviewVerdict.Approve, "Looks right.", _head, 3), (review.Verdict, review.Body, review.ExpectedHead, review.Comments.Count));
    }

    [Fact]
    public async Task The_same_press_again_posts_nothing()
    {
        _ = await Send(Request());

        var again = await Send(Request());

        Assert.Equal("already-sent", again.Value.Outcome);
        _ = Assert.Single(_pull.Reviews);
    }

    [Fact]
    public async Task A_second_send_waits_until_the_first_has_its_answer()
    {
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var entered = 0;
        _forge.BeforeSubmitReview = async _ =>
        {
            entered++;
            await release.Task;
        };

        var first = Send(Request());
        var second = Send(Request());
        Assert.Equal(1, entered);

        release.SetResult();
        Assert.Equal(("sent", "already-sent"), ((await first).Value.Outcome, (await second).Value.Outcome));
        _ = Assert.Single(_pull.Reviews);
    }

    [Fact]
    public async Task A_token_in_the_text_or_in_a_comment_does_not_reach_the_forge()
    {
        var request = Request(comments: [new("src/Sync.cs", 41, "set " + MadeUpToken)]) with { Body = "fails with " + MadeUpToken };

        _ = await Send(request);

        var review = Assert.Single(_pull.Reviews).Value;
        Assert.Equal(("fails with [redacted]", "set [redacted]"), (review.Body, Assert.Single(review.Comments).Body));
    }

    [Fact]
    public async Task A_PR_that_moved_on_gets_nothing()
    {
        var sent = await Send(Request(head: new string('b', 40)));

        Assert.Equal("moved", sent.Value.Outcome);
        Assert.Empty(_pull.Reviews);
    }

    [Fact]
    public async Task A_line_outside_the_diff_is_refused_and_nothing_is_posted()
    {
        var sent = await Send(Request(comments: [new("src/Sync.cs", 900, "far")]));

        Assert.Equal("line-refused", sent.Value.Outcome);
        Assert.Empty(_pull.Reviews);
    }

    [Theory]
    [InlineData("other", 1, "SND-REVIEW-004")]
    [InlineData("api", 2, "SND-REVIEW-404")]
    public async Task A_PR_Sindri_does_not_hold_is_refused(string repo, int number, string code)
    {
        var sent = await Send(Request(repo, number));

        Assert.Equal(code, sent.Error.Code);
        Assert.Empty(_pull.Reviews);
    }

    [Fact]
    public async Task A_caller_that_is_neither_a_person_nor_a_session_sends_nothing()
    {
        var sent = await Send(Request(), CallerClass.Service);

        Assert.Equal(SindriErrors.AuthRefused.Code, sent.Error.Code);
        Assert.Empty(_pull.Reviews);
    }

    [Theory]
    [InlineData("approve", "", false, true)]
    [InlineData("comment", "", true, true)]
    [InlineData("comment", "why", false, true)]
    [InlineData("comment", " ", false, false)]
    [InlineData("request-changes", "", false, false)]
    [InlineData("merge", "why", false, false)]
    public void A_review_needs_a_verdict_and_something_to_say_unless_it_approves(string verdict, string body, bool comment, bool valid)
    {
        var request = new SendReviewRequest("acme", "api", 1, verdict, _head, Press, body, comment ? [_three[0]] : []);

        Assert.Equal(valid, new SendReviewValidator().Validate(request).IsSuccess);
    }

    [Theory]
    [InlineData("not-a-guid", "src/Sync.cs", 41, "text")]
    [InlineData(Press, "", 41, "text")]
    [InlineData(Press, "src/Sync.cs", 0, "text")]
    [InlineData(Press, "src/Sync.cs", 41, "  ")]
    public void A_press_id_and_every_comment_are_checked(string send, string path, int line, string text)
    {
        var request = new SendReviewRequest("acme", "api", 1, "comment", _head, send, "why", [new(path, line, text)]);

        Assert.False(new SendReviewValidator().Validate(request).IsSuccess);
    }

    private sealed class Mask : ITextScrubber
    {
        public string Scrub(string text) => text.Replace(MadeUpToken, "[redacted]", StringComparison.Ordinal);
    }

    private sealed class Repos : IReviewRepos
    {
        private static readonly string[] _synced = ["acme/api"];

        public ValueTask<Result<IReadOnlyList<string>>> Synced(CancellationToken cancellationToken) => ValueTask.FromResult<Result<IReadOnlyList<string>>>(_synced);
    }
}
