using System.Net;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Testing;

namespace Aw.Sindri.Ui.Tests.Api;

/// <summary>A rule that holds skills comes apart from the workflow bindings, with no workflow and no spec hash (issue 6782).</summary>
[Lane(TestLane.Unit)]
public sealed class SindriApiClientSkillRulesTests
{
    private const string Listed =
        """{"board":"brd-1","autoMove":true,"bindings":[],"circles":[],"skillRules":[{"id":"bnd_1","board":"brd-1","column":"In Review","event":"enter","actionName":null,"filter":null,"workflow":null,"workflowRevision":0,"specHash":null,"repo":null,"inputMap":null,"outcomeDestination":null,"paused":false,"disabled":false,"revision":1,"updatedAt":"2026-12-26T00:00:00Z","skills":[{"skill":"review","input":"pull"}]}]}""";

    [Fact]
    public async Task A_skills_rule_reads_apart_from_the_workflow_bindings()
    {
        var client = new SindriApiClient(new HttpClient(new Canned()), new InMemoryHumanToken("tok-1"), TimeProvider.System);

        var read = await client.ListBoardBindings(new Uri("http://127.0.0.1:7410/"), "brd-1", TestContext.Current.CancellationToken);

        Assert.True(read.IsSuccess, read.IsError ? read.Error.Message : null);
        Assert.Empty(read.Value.Bindings!); // why: the read succeeded
        var rule = Assert.Single(read.Value.SkillRules!); // why: the list holds one
        Assert.Null(rule.Workflow);
        Assert.Equal("review", Assert.Single(rule.Skills!).Skill, StringComparer.Ordinal); // why: a skills rule
    }

    private sealed class Canned : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(Listed, System.Text.Encoding.UTF8, "application/json") });
    }
}
