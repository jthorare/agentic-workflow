using System.Net;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Testing;

namespace Aw.Sindri.Ui.Tests.Api;

/// <summary>A rule that holds skills comes in a field this app does not read, so the board's rule list still reads (issue 6782).</summary>
[Lane(TestLane.Unit)]
public sealed class SindriApiClientSkillRulesTests
{
    private const string Listed =
        """{"board":"brd-1","autoMove":true,"bindings":[],"circles":[],"skillRules":[{"id":"bnd_1","board":"brd-1","column":"In Review","event":"enter","workflowRevision":0,"paused":false,"disabled":false,"revision":1,"updatedAt":"2026-12-26T00:00:00Z","skills":[{"skill":"review","input":"pull"}]}]}""";

    [Fact]
    public async Task A_list_with_a_skills_rule_reads_without_it()
    {
        var client = new SindriApiClient(new HttpClient(new Canned()), new InMemoryHumanToken("tok-1"), TimeProvider.System);

        var read = await client.ListBoardBindings(new Uri("http://127.0.0.1:7410/"), "brd-1", TestContext.Current.CancellationToken);

        Assert.True(read.IsSuccess, read.IsError ? read.Error.Message : null);
        Assert.Empty(read.Value.Bindings!);
    }

    private sealed class Canned : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(Listed, System.Text.Encoding.UTF8, "application/json") });
    }
}
