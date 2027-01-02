using System.Net;
using Aw.Kernel.Testing;
using Aw.Sindri.Tests.ApiGoldens;
using static Aw.Sindri.Tests.Callers.CallerRequests;

namespace Aw.Sindri.Tests.PickSessionModel;

/// <summary>The model-pick routes as shipped: a page on this computer is refused before the service, and a session that is not there is a 404.</summary>
[Lane(TestLane.Integration)]
public sealed class ModelPickEndpointsTests
{
    private const string Route = "/sindri/sessions/claude-code/aaaaaaaa-0000-4000-8000-00000000dead/model-pick";
    private const string Body = """{"agent":"codex","model":"gpt-5"}""";

    [Theory(Timeout = 120_000)]
    [InlineData(true, false, HttpStatusCode.NotFound, "SND-SESSION-404")]
    [InlineData(false, false, HttpStatusCode.NotFound, "SND-SESSION-404")]
    [InlineData(true, true, HttpStatusCode.Forbidden, "SND-API-008")]
    [InlineData(false, true, HttpStatusCode.Forbidden, "SND-API-008")]
    public async Task Both_verbs_refuse_an_Origin_and_answer_404_for_an_unknown_session(bool post, bool fromPage, HttpStatusCode status, string code)
    {
        await using var host = await AgentChoicesScenarios.Start(TestContext.Current.CancellationToken);
        await ViewScenarios.CatchUp(host, TestContext.Current.CancellationToken);   // why: both commands read the views, so they must be live first
        var headers = ItemScenarios.Human(host);
        var request = post ? Post(Route, Body, headers) : Delete(Route, headers);
        if (fromPage)
        {
            request.Headers.Add("Origin", "http://localhost:5173");
        }

        var answer = await host.Http.Ask(request);

        Assert.Equal(status, answer.Status);
        Assert.Contains(code, answer.Body, StringComparison.Ordinal);
    }
}
