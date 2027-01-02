using System.Net;
using Aw.Kernel.Testing;
using Aw.Sindri.Contracts.Workflows;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Testing;

namespace Aw.Sindri.Ui.Tests.Api;

/// <summary>The answer to a workflow step leaves the app: the route and the body.</summary>
[Lane(TestLane.Unit)]
public sealed class SindriApiClientAnswerStepTests
{
    [Fact]
    public async Task An_answer_is_posted_with_its_body_and_the_reply_is_read()
    {
        using var server = new Recording();
        var client = new SindriApiClient(new HttpClient(server), new InMemoryHumanToken("tok-1"), TimeProvider.System);

        var answered = await client.AnswerStep(new Uri("http://127.0.0.1:7410/"), "run 1", "ask", new AnswerStepBody(Choice: "yes", Ask: 3), TestContext.Current.CancellationToken);

        Assert.Equal("yes", answered.Value.Answer);
        Assert.Equal(("POST", "/sindri/workflow-runs/run%201/nodes/ask/answer"), (server.Method, server.Path));
        Assert.Contains("\"choice\":\"yes\"", server.Body, StringComparison.Ordinal);
        Assert.Contains("\"ask\":3", server.Body, StringComparison.Ordinal);
    }

    private sealed class Recording : HttpMessageHandler
    {
        public string? Method { get; private set; }

        public string? Path { get; private set; }

        public string Body { get; private set; } = string.Empty;

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            (Method, Path) = (request.Method.Method, request.RequestUri?.AbsolutePath);
            Body = request.Content is null ? string.Empty : await request.Content.ReadAsStringAsync(cancellationToken);
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("""{"answer":"yes"}""") };
        }
    }
}
