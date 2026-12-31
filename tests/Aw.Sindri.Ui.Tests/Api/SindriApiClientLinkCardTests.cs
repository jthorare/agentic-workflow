using System.Net;
using System.Text;
using Aw.Kernel.Testing;
using Aw.Sindri.Contracts.Boards;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Testing;

namespace Aw.Sindri.Ui.Tests.Api;

/// <summary>What the client sends to link a card to its pull request (issue 6316).</summary>
[Lane(TestLane.Unit)]
public sealed class SindriApiClientLinkCardTests
{
    [Fact]
    public async Task LinkBoardCard_posts_the_card_the_kind_the_reference_primary_and_the_version()
    {
        using var handler = new Canned();
        using var http = new HttpClient(handler);

        var linked = await new SindriApiClient(http, new InMemoryHumanToken("tok-1"), TimeProvider.System)
            .LinkBoardCard(new Uri("http://127.0.0.1:7410/"), new LinkBoardCardBody("crd_1", "pr", "acme/api#42", Primary: true, Version: 3), TestContext.Current.CancellationToken);

        Assert.True(linked.IsSuccess, linked.IsError ? linked.Error.Message : string.Empty);
        Assert.Equal(("/sindri/board-cards/link", """{"card":"crd_1","kind":"pr","reference":"acme/api#42","primary":true,"version":3}"""), handler.Seen);
    }

    [Fact]
    public async Task LinkBoardCard_posts_a_branch_link_with_primary_false_and_the_version()
    {
        using var handler = new Canned();
        using var http = new HttpClient(handler);

        var linked = await new SindriApiClient(http, new InMemoryHumanToken("tok-1"), TimeProvider.System)
            .LinkBoardCard(new Uri("http://127.0.0.1:7410/"), new LinkBoardCardBody("crd_1", "branch", "acme/api:work/link-branch", Primary: false, Version: 3), TestContext.Current.CancellationToken);

        Assert.True(linked.IsSuccess, linked.IsError ? linked.Error.Message : string.Empty);
        Assert.Equal(("/sindri/board-cards/link", """{"card":"crd_1","kind":"branch","reference":"acme/api:work/link-branch","primary":false,"version":3}"""), handler.Seen);
    }

    private sealed class Canned : HttpMessageHandler
    {
        internal (string Path, string Body) Seen { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Seen = (request.RequestUri!.AbsolutePath, await request.Content!.ReadAsStringAsync(cancellationToken));
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{}", Encoding.UTF8, "application/json") };
        }
    }
}
