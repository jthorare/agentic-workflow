using System.Globalization;
using System.Net;
using System.Text;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Platform;
using Aw.Sindri.Ui.Terminal;
using Aw.Sindri.Ui.Testing;

namespace Aw.Sindri.Ui.Tests.Terminal;

/// <summary>The real stopper turns every answer into words, so Stop never throws on the UI thread (#3382) and never shows a bare number for a refusal (#7150).</summary>
[Lane(TestLane.Unit)]
public sealed class HttpSessionStopperTests
{
    private static readonly Uri _api = new("http://127.0.0.1:7410/");

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private sealed class Throwing(Exception error) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) => throw error;
    }

    private sealed class Answering(HttpStatusCode status, string body) : HttpMessageHandler
    {
        public string Asked { get; private set; } = string.Empty;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Asked = $"{request.Method} {request.RequestUri!.AbsolutePath}";   // why: the stopper always sets the address
            return Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") });
        }
    }

    private static async Task<SessionStopAnswer> Stop(HttpMessageHandler handler)
    {
        using var http = new HttpClient(handler);
        return await new HttpSessionStopper(http, new InMemoryHumanToken("tok")).Stop(_api, "claude-code", "ideas", Token);
    }

    [Fact]
    public async Task A_request_that_times_out_says_that_Sindri_did_not_answer() =>
        Assert.Equal(SessionStopAnswer.Failed("Sindri didn't answer"), await Stop(new Throwing(new TaskCanceledException("The request was canceled due to the configured HttpClient.Timeout."))));

    [Theory]
    [InlineData("ended", false)]
    [InlineData("gone", true)]
    public async Task A_stop_says_whether_the_agent_had_ended_before(string outcome, bool gone)
    {
        var handler = new Answering(HttpStatusCode.OK, $$"""{"outcome":"{{outcome}}"}""");

        Assert.Equal(new SessionStopAnswer(Stopped: true, gone), await Stop(handler));
        Assert.Equal("POST /sindri/sessions/claude-code/ideas/stop", handler.Asked);
    }

    [Theory]
    [InlineData(409, """{"title":"SND-SESSION-410","detail":"Sindri didn't start this agent"}""", "Sindri didn't start this agent")]
    [InlineData(404, """{"title":"Not Found"}""", "this Sindri is older than the app and has no stop route")]
    [InlineData(404, "", "this Sindri is older than the app and has no stop route")]
    [InlineData(502, "<html>", "502")]
    public async Task A_refusal_says_why(int status, string body, string why) =>
        Assert.Equal(SessionStopAnswer.Failed(why), await Stop(new Answering((HttpStatusCode)status, body)));

    [Theory]
    [InlineData(200, """{"commands":["npm run dev"],"more":2}""", "npm run dev +2")]
    [InlineData(404, "", null)]
    public async Task What_the_agent_runs_is_read_or_unknown(int status, string body, string? expected)
    {
        var handler = new Answering((HttpStatusCode)status, body);
        using var http = new HttpClient(handler);

        var running = await new HttpSessionStopper(http, new InMemoryHumanToken("tok")).Commands(_api, "claude-code", "ideas", Token);

        Assert.Equal(expected, running is null ? null : string.Create(CultureInfo.InvariantCulture, $"{string.Join(',', running.Commands)} +{running.More}"));
        Assert.Equal("GET /sindri/sessions/claude-code/ideas/commands", handler.Asked);
    }
}
