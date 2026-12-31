using System.Net;
using System.Text;
using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Contracts.Boards;
using Aw.Sindri.Contracts.Reviews;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Api.Reviews;
using Aw.Sindri.Ui.Testing;

namespace Aw.Sindri.Ui.Tests.Api;

/// <summary>Verifies all PR 1 consolidated ISindriApi parity methods serialize and deserialize cleanly.</summary>
[Lane(TestLane.Unit)]
public sealed class SindriApiParityTests
{
    private static readonly Uri _url = new("http://127.0.0.1:7410/");

    [Fact]
    public async Task RestartMate_supports_fresh_true_and_false()
    {
        const string reply = """{"state":"running","session":"snd-mate","provider":"claude-code","model":"opus","note":"Fresh start."}""";
        using var handler = new Canned(reply);
        using var http = new HttpClient(handler);
        var client = new SindriApiClient(http, new InMemoryHumanToken("tok-1"), TimeProvider.System);

        var resume = await client.RestartMate(_url, fresh: false, TestContext.Current.CancellationToken);
        Assert.True(resume.IsSuccess, resume.IsError ? resume.Error.Message : string.Empty);
        Assert.Equal("/sindri/mate/restart", handler.PathAndQuery);

        var fresh = await client.RestartMate(_url, fresh: true, TestContext.Current.CancellationToken);
        Assert.True(fresh.IsSuccess, fresh.IsError ? fresh.Error.Message : string.Empty);
        Assert.Equal("/sindri/mate/restart?fresh=true", handler.PathAndQuery);
        Assert.Equal(("claude-code", "opus", "Fresh start."), (fresh.Value.Provider, fresh.Value.Model, fresh.Value.Note));
    }

    [Fact]
    public async Task MateAsks_endpoints_serialize_and_deserialize_cleanly()
    {
        const string asksJson = """[{"id":"0193f000-0001-7000-8000-000000000001","card":"crd_1","status":"waiting","question":"Ship it?","askedBy":"session:a","askedAt":"2026-12-30T12:00:00Z","delivery":"delivered"}]""";
        using var asksHandler = new Canned(asksJson);
        using var asksHttp = new HttpClient(asksHandler);
        var asksClient = new SindriApiClient(asksHttp, new InMemoryHumanToken("tok-1"), TimeProvider.System);

        var listed = await asksClient.ListMateAsks(_url, TestContext.Current.CancellationToken);
        Assert.True(listed.IsSuccess, listed.IsError ? listed.Error.Message : string.Empty);
        Assert.Equal("/sindri/mate/asks", asksHandler.PathAndQuery);
        Assert.Equal("Ship it?", Assert.Single(listed.Value).Question);

        const string answeredJson = """{"id":"0193f000-0001-7000-8000-000000000001","card":"crd_1","status":"answered","question":"Ship it?","askedBy":"session:a","askedAt":"2026-12-30T12:00:00Z","delivery":"delivered","answer":"Yes.","answeredBy":"remote:dev_1"}""";
        using var ansHandler = new Canned(answeredJson);
        using var ansHttp = new HttpClient(ansHandler);
        var ansClient = new SindriApiClient(ansHttp, new InMemoryHumanToken("tok-1"), TimeProvider.System);

        var one = await ansClient.GetMateAsk(_url, "0193f000-0001-7000-8000-000000000001", TestContext.Current.CancellationToken);
        Assert.True(one.IsSuccess);
        Assert.Equal("/sindri/mate/asks/0193f000-0001-7000-8000-000000000001", ansHandler.PathAndQuery);

        var answered = await ansClient.AnswerMateAsk(_url, "0193f000-0001-7000-8000-000000000001", new AnswerMateAskBody("Yes."), TestContext.Current.CancellationToken);
        Assert.True(answered.IsSuccess);
        Assert.Equal(("/sindri/mate/asks/0193f000-0001-7000-8000-000000000001/answer", """{"answer":"Yes."}"""), (ansHandler.PathAndQuery, ansHandler.Body));
    }

    [Fact]
    public async Task StandingInstructions_endpoints_serialize_and_deserialize_cleanly()
    {
        const string instJson = """{"all":"Be concise.","board":"Test everything.","allSha256":"abc","boardSha256":"def"}""";
        using var getInstHandler = new Canned(instJson);
        using var getInstHttp = new HttpClient(getInstHandler);
        var getInstClient = new SindriApiClient(getInstHttp, new InMemoryHumanToken("tok-1"), TimeProvider.System);

        var read = await getInstClient.GetStandingInstructions(_url, "brd_1", TestContext.Current.CancellationToken);
        Assert.True(read.IsSuccess);
        Assert.Equal("/sindri/instructions?board=brd_1", getInstHandler.PathAndQuery);
        Assert.Equal(("Be concise.", "Test everything.", "abc", "def"), (read.Value.All, read.Value.Board, read.Value.AllSha256, read.Value.BoardSha256));

        const string setInstJson = """{"board":"brd_1","characters":11}""";
        using var setInstHandler = new Canned(setInstJson);
        using var setInstHttp = new HttpClient(setInstHandler);
        var setInstClient = new SindriApiClient(setInstHttp, new InMemoryHumanToken("tok-1"), TimeProvider.System);

        var saved = await setInstClient.SetStandingInstructions(_url, new SetStandingInstructionsBody("Be concise.", "brd_1", "abc"), TestContext.Current.CancellationToken);
        Assert.True(saved.IsSuccess);
        Assert.Equal(("/sindri/instructions", """{"text":"Be concise.","board":"brd_1","expectedSha256":"abc"}"""), (setInstHandler.PathAndQuery, setInstHandler.Body));
    }

    [Fact]
    public async Task SubmitPullReview_posts_to_submit_route_and_maps_SND_REVIEW_011_to_015()
    {
        var head = new string('a', 40);
        using var handler = new Canned("""{"already":false}""");
        using var http = new HttpClient(handler);
        var client = new SindriApiClient(http, new InMemoryHumanToken("tok-1"), TimeProvider.System);

        var sent = await client.SubmitPullReview(_url, "acme/api", 42, new SubmitPullReviewSend(head, "approve", "LGTM", "req-1"), TestContext.Current.CancellationToken);
        Assert.True(sent.IsSuccess, sent.IsError ? sent.Error.Message : string.Empty);
        Assert.False(sent.Value.Already);
        Assert.Equal("/sindri/reviews/acme/api/42/submit", handler.PathAndQuery);
        Assert.Contains("\"expectedHead\":\"" + head + "\"", handler.Body, StringComparison.Ordinal);
        Assert.Contains("\"verdict\":\"approve\"", handler.Body, StringComparison.Ordinal);
        Assert.Contains("\"clientRequestId\":\"req-1\"", handler.Body, StringComparison.Ordinal);

        Assert.True(ReviewSubmitErrors.IsHeadMoved(new Error("SND-REVIEW-011", ErrorKind.Conflict, "moved")));
        Assert.True(ReviewSubmitErrors.IsSecretRefused(new Error("SND-REVIEW-013", ErrorKind.Invalid, "secret")));
        Assert.True(ReviewSubmitErrors.IsRejected(new Error("SND-REVIEW-014", ErrorKind.Conflict, "422")));
        Assert.True(ReviewSubmitErrors.IsUnavailable(new Error("SND-REVIEW-015", ErrorKind.Unavailable, "lost")));
        Assert.Contains("New commits", ReviewSubmitErrors.Describe(new Error("SND-REVIEW-011", ErrorKind.Conflict, "moved")), StringComparison.Ordinal);
        Assert.Contains("secret", ReviewSubmitErrors.Describe(new Error("SND-REVIEW-013", ErrorKind.Invalid, "secret")), StringComparison.OrdinalIgnoreCase);
        Assert.Contains("GitHub did not answer", ReviewSubmitErrors.Describe(new Error("SND-REVIEW-015", ErrorKind.Unavailable, "lost")), StringComparison.Ordinal);
    }

    private sealed class Canned(string reply) : HttpMessageHandler
    {
        internal string PathAndQuery { get; private set; } = string.Empty;

        internal string Body { get; private set; } = string.Empty;

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Body = request.Content is null ? string.Empty : await request.Content.ReadAsStringAsync(cancellationToken);
            PathAndQuery = request.RequestUri!.PathAndQuery;
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(reply, Encoding.UTF8, "application/json") };
        }
    }
}
